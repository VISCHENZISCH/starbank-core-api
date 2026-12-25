using System.Net;
using System.Text;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.RH.ApiCore;

namespace StarBank.BackOffice.Tests.RH;

/// <summary>HttpEmployesApi face à un faux serveur qui renvoie du XML tel que l'API Core l'émet.</summary>
public class HttpEmployesApiTests
{
    private static readonly Guid Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000001001");
    private static readonly AuteurRH Auteur = new(Guid.NewGuid(), "rh.01", false);
    private const string Motif = "Fin de contrat au 31 décembre, demande de la direction.";

    private sealed record Appel(HttpMethod Methode, string Chemin, string Corps, IReadOnlyDictionary<string, string> EnTetes);

    private sealed class FauxServeur(Func<Appel, (HttpStatusCode, string)> reponse) : HttpMessageHandler
    {
        public List<Appel> Appels { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            var corps = requete.Content is null ? "" : await requete.Content.ReadAsStringAsync(ct);
            var appel = new Appel(requete.Method, requete.RequestUri!.PathAndQuery, corps,
                requete.Headers.ToDictionary(h => h.Key, h => string.Join(',', h.Value)));
            Appels.Add(appel);
            var (statut, xml) = reponse(appel);
            return new HttpResponseMessage(statut) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") };
        }
    }

    private static (HttpEmployesApi Api, FauxServeur Serveur) Creer(Func<Appel, (HttpStatusCode, string)> reponse)
    {
        var serveur = new FauxServeur(reponse);
        return (new HttpEmployesApi(new HttpClient(serveur) { BaseAddress = new Uri("https://api-core.test/") }), serveur);
    }

    private static string Employe(string login = "conseiller.03", string role = "Conseiller", bool actif = true, bool provisoire = false,
        string derniere = "<DerniereConnexion>2026-12-17T08:30:00Z</DerniereConnexion>", bool sf = true, bool bloque = false) =>
        $"""
        <Employe><Id>{Id}</Id><Matricule>CNS-003</Matricule><Nom>R. Agossou</Nom><Login>{login}</Login><Role>{role}</Role>
        <Actif>{actif.ToString().ToLowerInvariant()}</Actif><DoitChangerMotDePasse>{provisoire.ToString().ToLowerInvariant()}</DoitChangerMotDePasse>
        <CreeLe>2026-03-02T08:30:00Z</CreeLe>{derniere}<SecondFacteurActif>{sf.ToString().ToLowerInvariant()}</SecondFacteurActif>
        <SecondFacteurBloque>{bloque.ToString().ToLowerInvariant()}</SecondFacteurBloque></Employe>
        """;

    private static string Probleme(int statut, string detail, string extension = "") =>
        $"""<problem xmlns="urn:ietf:rfc:7807"><title>Titre</title><status>{statut}</status><detail>{detail}</detail><instance>/api/employes</instance>{extension}</problem>""";

    [Fact]
    public async Task Lister_lit_les_employes_avec_second_facteur_et_derniere_connexion()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, "<Employes>"
            + Employe()
            + Employe("guichet.04", "Guichetier", derniere: """<DerniereConnexion xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:nil="true" />""", sf: false, provisoire: true)
            + Employe("compta.03", "Comptable", bloque: true)
            + "</Employes>"));

        var liste = await api.ListerAsync(CancellationToken.None);

        Assert.Equal("api/employes", serveur.Appels.Single().Chemin.TrimStart('/'));
        Assert.Equal(3, liste.Count);
        Assert.Equal(RolesApi.Conseiller, liste[0].Role);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 8, 30, 0, TimeSpan.Zero), liste[0].DerniereConnexion);
        Assert.Equal(EtatSecondFacteur.Actif, liste[0].SecondFacteur);
        Assert.Null(liste[1].DerniereConnexion);
        Assert.Equal(EtatSecondFacteur.AEnroler, liste[1].SecondFacteur);
        Assert.True(liste[1].DoitChangerMotDePasse);
        Assert.Equal(EtatSecondFacteur.Bloque, liste[2].SecondFacteur);
    }

    [Fact]
    public async Task Lister_lit_la_derniere_adresse_ip_facultative()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.OK, "<Employes>"
            + Employe(derniere: "<DerniereConnexion>2026-12-17T08:30:00Z</DerniereConnexion><DerniereAdresseIp>10.10.30.21</DerniereAdresseIp>")
            + Employe("guichet.04", "Guichetier", derniere: "")
            + "</Employes>"));

        var liste = await api.ListerAsync(CancellationToken.None);

        Assert.Equal("10.10.30.21", liste[0].DerniereAdresseIp);
        Assert.Null(liste[1].DerniereAdresseIp);
    }

    [Fact]
    public async Task Lire_assemble_la_fiche_et_le_journal_les_plus_recents_d_abord()
    {
        var (api, serveur) = Creer(a => a.Chemin.EndsWith("/journal")
            ? (HttpStatusCode.OK, $$"""
                <Journal>
                  <Entree><Horodatage>2026-12-10T09:00:00Z</Horodatage><Auteur>rh.01</Auteur><Action>POST api/employes/{id:guid}/desactiver</Action><Resultat>200</Resultat><Motif>{{Motif}}</Motif></Entree>
                  <Entree><Horodatage>2026-12-12T09:00:00Z</Horodatage><Auteur>inconnu</Auteur><Action>POST api/auth/connexion</Action><Resultat>401</Resultat></Entree>
                  <Entree><Horodatage>2026-03-02T08:30:00Z</Horodatage><Auteur>rh.02</Auteur><Action>POST api/employes</Action><Resultat>201</Resultat></Entree>
                </Journal>
                """)
            : (HttpStatusCode.OK, Employe()));

        var fiche = await api.LireAsync(Id, CancellationToken.None);

        Assert.NotNull(fiche);
        Assert.Equal([$"/api/employes/{Id}", $"/api/employes/{Id}/journal"], serveur.Appels.Select(a => a.Chemin));
        Assert.Equal(new DateOnly(2026, 3, 2), fiche!.EntreLe);
        // La création vient du journal de l'API, avec son auteur : plus de ligne ajoutée par le back-office.
        Assert.Equal(["Connexion · refusée (401)", "Désactivation du compte", "Création du compte · mot de passe provisoire"], fiche.Journal.Select(j => j.Action));
        Assert.Equal("rh.02", fiche.Journal[2].Auteur);
        var desactivation = fiche.Journal[1];
        Assert.True(desactivation.Sensible);
        Assert.Equal(Motif, desactivation.Motif);
        Assert.Equal("rh.01", desactivation.Auteur);
        Assert.False(fiche.Journal[0].Sensible);
    }

    [Fact]
    public async Task Lire_renvoie_null_sur_404()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.NotFound, Probleme(404, "Employé introuvable.")));

        Assert.Null(await api.LireAsync(Id, CancellationToken.None));
        Assert.Single(serveur.Appels);
    }

    [Fact]
    public async Task Creer_201_est_cree_et_envoie_la_cle_d_idempotence()
    {
        var cle = Guid.NewGuid();
        var (api, serveur) = Creer(_ => (HttpStatusCode.Created, Employe()));

        var r = await api.CreerAsync(Auteur, new DemandeEmploye(cle, "CNS-003", "R. Agossou", "conseiller.03", RolesApi.Conseiller, "kT7m-Qp4r-Zx9w"), CancellationToken.None);

        Assert.Equal(IssueCreationEmploye.Cree, r.Issue);
        Assert.Equal(Id, r.Id);
        var appel = serveur.Appels.Single();
        Assert.Equal(cle.ToString(), appel.EnTetes["Idempotency-Key"]);
        Assert.Contains("<MotDePasse>kT7m-Qp4r-Zx9w</MotDePasse>", appel.Corps);
        Assert.Contains("<Role>Conseiller</Role>", appel.Corps);
    }

    [Fact]
    public async Task Creer_200_signale_une_cle_deja_vue()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.OK, Employe()));

        var r = await api.CreerAsync(Auteur, new DemandeEmploye(Guid.NewGuid(), "CNS-003", "R. Agossou", "conseiller.03", RolesApi.Conseiller, "kT7m-Qp4r-Zx9w"), CancellationToken.None);

        Assert.Equal(IssueCreationEmploye.DejaCree, r.Issue);
        Assert.Equal(Id, r.Id);
    }

    [Theory]
    [InlineData("Matricule")]
    [InlineData("Login")]
    public async Task Creer_409_donne_le_champ_en_doublon(string champ)
    {
        var (api, _) = Creer(_ => (HttpStatusCode.Conflict, Probleme(409, "Existe déjà.", $"<champ>{champ}</champ>")));

        var r = await api.CreerAsync(Auteur, new DemandeEmploye(Guid.NewGuid(), "CNS-003", "R. Agossou", "conseiller.03", RolesApi.Conseiller, "kT7m-Qp4r-Zx9w"), CancellationToken.None);

        Assert.Equal(IssueCreationEmploye.Doublon, r.Issue);
        Assert.Equal(champ, r.Champ);
    }

    [Fact]
    public async Task Creer_refus_metier_et_panne()
    {
        var demande = new DemandeEmploye(Guid.NewGuid(), "ADM-009", "A. B.", "admin.09", RolesApi.Administrateur, "kT7m-Qp4r-Zx9w");
        var (refus, _) = Creer(_ => (HttpStatusCode.Forbidden, Probleme(403, "Seul un administrateur peut créer un administrateur.")));
        var r = await refus.CreerAsync(Auteur, demande, CancellationToken.None);
        Assert.Equal(IssueCreationEmploye.Refuse, r.Issue);
        Assert.Equal("Seul un administrateur peut créer un administrateur.", r.Refus);

        var (panne, _) = Creer(_ => (HttpStatusCode.InternalServerError, "<erreur/>"));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => panne.CreerAsync(Auteur, demande, CancellationToken.None));
        Assert.True(e.EstIndisponible);
    }

    [Theory]
    [InlineData(DecisionEmploye.Desactiver, "desactiver")]
    [InlineData(DecisionEmploye.Reactiver, "reactiver")]
    public async Task Changer_etat_poste_le_motif(DecisionEmploye decision, string route)
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, Employe()));

        var r = await api.ChangerEtatAsync(Auteur, Id, decision, Motif, CancellationToken.None);

        Assert.Equal(IssueChangementEmploye.Fait, r.Issue);
        var appel = serveur.Appels.Single();
        Assert.Equal(HttpMethod.Post, appel.Methode);
        Assert.Equal($"/api/employes/{Id}/{route}", appel.Chemin);
        Assert.Contains($"<Motif>{Motif}</Motif>", appel.Corps);
        Assert.Contains("<ChangementEtat>", appel.Corps);
    }

    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity, 422, "Vous ne pouvez pas désactiver votre propre compte.")]
    [InlineData(HttpStatusCode.Forbidden, 403, "Seul un administrateur peut agir sur le compte d'un administrateur.")]
    [InlineData(HttpStatusCode.Conflict, 409, "La ressource a été modifiée par une autre opération. Réessayez.")]
    public async Task Refus_metier_porte_le_detail_de_l_api(HttpStatusCode statut, int code, string detail)
    {
        var (api, _) = Creer(_ => (statut, Probleme(code, detail)));

        var r = await api.ChangerEtatAsync(Auteur, Id, DecisionEmploye.Desactiver, Motif, CancellationToken.None);

        Assert.Equal(IssueChangementEmploye.Refuse, r.Issue);
        Assert.Equal(detail, r.Refus);
    }

    [Fact]
    public async Task Action_sur_employe_inconnu_et_panne()
    {
        var (inconnu, _) = Creer(_ => (HttpStatusCode.NotFound, Probleme(404, "Employé introuvable.")));
        Assert.Equal(IssueChangementEmploye.Introuvable,
            (await inconnu.ReinitialiserSecondFacteurAsync(Auteur, Id, Motif, CancellationToken.None)).Issue);

        var (panne, _) = Creer(_ => (HttpStatusCode.ServiceUnavailable, ""));
        await Assert.ThrowsAsync<ApiCoreException>(() => panne.ChangerEtatAsync(Auteur, Id, DecisionEmploye.Reactiver, Motif, CancellationToken.None));
    }

    [Fact]
    public async Task Changer_de_role_envoie_le_role_et_le_motif_en_PUT()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, Employe()));

        Assert.Equal(IssueChangementEmploye.Fait, (await api.ChangerRoleAsync(Auteur, Id, "Conseiller", Motif, CancellationToken.None)).Issue);

        var appel = serveur.Appels.Single();
        Assert.Equal((HttpMethod.Put, $"/api/employes/{Id}/role"), (appel.Methode, appel.Chemin));
        Assert.Contains($"<ChangementRole><Role>Conseiller</Role><Motif>{Motif}</Motif></ChangementRole>", appel.Corps);
    }

    [Fact]
    public async Task Reinitialisations_envoient_motif_et_mot_de_passe_provisoire()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, Employe()));

        await api.ReinitialiserMotDePasseAsync(Auteur, Id, "kT7m-Qp4r-Zx9w", Motif, CancellationToken.None);
        await api.ReinitialiserSecondFacteurAsync(Auteur, Id, Motif, CancellationToken.None);

        Assert.Equal($"/api/employes/{Id}/reinitialiser-mot-de-passe", serveur.Appels[0].Chemin);
        Assert.Contains("<NouveauMotDePasse>kT7m-Qp4r-Zx9w</NouveauMotDePasse>", serveur.Appels[0].Corps);
        Assert.Contains($"<Motif>{Motif}</Motif>", serveur.Appels[0].Corps);
        Assert.Equal($"/api/employes/{Id}/reinitialiser-second-facteur", serveur.Appels[1].Chemin);
        Assert.Contains($"<Motif>{Motif}</Motif>", serveur.Appels[1].Corps);
    }
}
