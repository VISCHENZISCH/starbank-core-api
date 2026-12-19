using System.Net;
using System.Text;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Guichet.ApiCore;

namespace StarBank.BackOffice.Tests.Guichet;

/// <summary>HttpGuichetApi face à un faux serveur qui renvoie du XML tel que l'API Core l'émet.</summary>
public class HttpGuichetApiTests
{
    private static readonly Guichetier Moi = new(Guid.NewGuid(), "guichet.01");
    private static readonly Guid Cle = Guid.Parse("5b0d7c10-0000-4000-8000-000000000001");

    /// <summary>Samedi 19 décembre 2026, 23 h 30 UTC : déjà dimanche 20 décembre, 0 h 30, à l'agence (UTC+1).</summary>
    private static readonly DateTimeOffset Maintenant = new(2026, 12, 19, 23, 30, 0, TimeSpan.Zero);

    private sealed class HorlogeFixe(DateTimeOffset maintenant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => maintenant;
    }

    private sealed record Appel(HttpMethod Methode, string Chemin, string Corps);

    private sealed class FauxServeur(Func<Appel, (HttpStatusCode, string)> reponse) : HttpMessageHandler
    {
        public List<Appel> Appels { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            var corps = requete.Content is null ? "" : await requete.Content.ReadAsStringAsync(ct);
            var appel = new Appel(requete.Method, requete.RequestUri!.PathAndQuery, corps);
            Appels.Add(appel);
            var (statut, xml) = reponse(appel);
            return new HttpResponseMessage(statut) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") };
        }
    }

    private static (HttpGuichetApi Api, FauxServeur Serveur) Creer(Func<Appel, (HttpStatusCode, string)> reponse)
    {
        var serveur = new FauxServeur(reponse);
        return (new HttpGuichetApi(new HttpClient(serveur) { BaseAddress = new Uri("https://api-core.test/") }, new HorlogeFixe(Maintenant)), serveur);
    }

    private static string Probleme(int statut, string code, string detail) =>
        $"""<problem xmlns="urn:ietf:rfc:7807"><title>Refus</title><status>{statut}</status><detail>{detail}</detail><code>{code}</code></problem>""";

    private const string CaisseOuverte =
        """
        <Caisse><Jour>2026-12-20</Jour><Statut>Ouverte</Statut><FondsOuverture>5000000</FondsOuverture>
        <OuverteLe>2026-12-19T22:45:00Z</OuverteLe>
        <Operations>
          <Operation><Reference>GUI-9</Reference><NumeroCompte>CPT-0091</NumeroCompte><Titulaire>Akpédjé Houénou</Titulaire><Sens>Retrait</Sens>
            <Montant>2500000.50</Montant><Statut>Rejetee</Statut><SaisieLe>2026-12-19T23:10:00Z</SaisieLe><Motif>Achat</Motif><MotifRejet>Signature différente</MotifRejet></Operation>
          <Operation><Reference>GUI-8</Reference><NumeroCompte>CPT-0133</NumeroCompte><Titulaire>Rachida Bello</Titulaire><Sens>Depot</Sens>
            <Montant>150000</Montant><Statut>Executee</Statut><SaisieLe>2026-12-19T23:05:00Z</SaisieLe></Operation>
        </Operations></Caisse>
        """;

    // ---------- Caisse ----------

    [Fact]
    public async Task Lire_la_caisse_demande_le_jour_de_l_agence_et_convertit_les_operations()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, CaisseOuverte));

        var c = await api.LireCaisseAsync(Moi, CancellationToken.None);

        Assert.Equal(HttpMethod.Get, serveur.Appels.Single().Methode);
        Assert.Equal("/api/guichet/caisse?jour=2026-12-20", serveur.Appels.Single().Chemin);
        Assert.Equal(new DateOnly(2026, 12, 20), c.Jour);
        Assert.Equal(StatutCaisse.Ouverte, c.Statut);
        Assert.Equal(5_000_000m, c.FondsOuverture);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 22, 45, 0, TimeSpan.Zero), c.OuverteLe);
        Assert.Null(c.ClotureeLe);
        Assert.Null(c.EspecesComptees);
        Assert.Equal(2, c.Operations.Count);
        var rejetee = c.Operations[0];
        Assert.Equal(("GUI-9", "CPT-0091", SensGuichet.Retrait, 2_500_000.50m, StatutOperationGuichet.Rejetee), (rejetee.Reference, rejetee.Compte, rejetee.Sens, rejetee.Montant, rejetee.Statut));
        Assert.Equal("Signature différente", rejetee.MotifRejet);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 23, 10, 0, TimeSpan.Zero), rejetee.SaisieLe);
        Assert.Null(c.Operations[1].Motif);
        Assert.Null(c.Operations[1].MotifRejet);
    }

    [Fact]
    public async Task Lire_une_caisse_non_ouverte_et_une_caisse_cloturee()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.OK, "<Caisse><Jour>2026-12-20</Jour><Statut>NonOuverte</Statut><FondsOuverture>0</FondsOuverture><Operations /></Caisse>"));
        var non = await api.LireCaisseAsync(Moi, CancellationToken.None);
        Assert.Equal(StatutCaisse.NonOuverte, non.Statut);
        Assert.Empty(non.Operations);

        var (api2, _) = Creer(_ => (HttpStatusCode.OK,
            "<Caisse><Jour>2026-12-20</Jour><Statut>Cloturee</Statut><FondsOuverture>5000000</FondsOuverture><OuverteLe>2026-12-19T22:45:00Z</OuverteLe>" +
            "<ClotureeLe>2026-12-20T16:00:00Z</ClotureeLe><EspecesComptees>4800000.25</EspecesComptees><Operations /></Caisse>"));
        var cloturee = await api2.LireCaisseAsync(Moi, CancellationToken.None);
        Assert.Equal(StatutCaisse.Cloturee, cloturee.Statut);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 16, 0, 0, TimeSpan.Zero), cloturee.ClotureeLe);
        Assert.Equal(4_800_000.25m, cloturee.EspecesComptees);
    }

    [Fact]
    public async Task Ouvrir_la_caisse_envoie_le_fonds_et_rend_la_caisse()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, CaisseOuverte));

        var r = await api.OuvrirCaisseAsync(Moi, 5_000_000m, CancellationToken.None);

        var appel = serveur.Appels.Single();
        Assert.Equal(HttpMethod.Post, appel.Methode);
        Assert.Equal("/api/guichet/caisse/ouvrir", appel.Chemin);
        Assert.Contains("<OuvertureCaisse>", appel.Corps);
        Assert.Contains("<FondsOuverture>5000000</FondsOuverture>", appel.Corps);
        Assert.False(r.Refusee);
        Assert.Equal(StatutCaisse.Ouverte, r.Caisse!.Statut);
    }

    [Fact]
    public async Task Cloturer_la_caisse_envoie_les_especes_comptees()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, CaisseOuverte.Replace("Ouverte", "Cloturee")));

        var r = await api.CloturerCaisseAsync(Moi, 4_800_000m, CancellationToken.None);

        Assert.Equal("/api/guichet/caisse/cloturer", serveur.Appels.Single().Chemin);
        Assert.Contains("<ClotureCaisse>", serveur.Appels.Single().Corps);
        Assert.Contains("<EspecesComptees>4800000</EspecesComptees>", serveur.Appels.Single().Corps);
        Assert.Equal(StatutCaisse.Cloturee, r.Caisse!.Statut);
    }

    [Theory]
    [InlineData("CaisseDejaOuverte", true)]
    [InlineData("CaisseFermee", false)]
    [InlineData("CaisseCloturee", false)]
    public async Task Les_refus_de_caisse_donnent_le_detail_de_l_api(string code, bool ouverture)
    {
        var (api, _) = Creer(_ => (HttpStatusCode.UnprocessableEntity, Probleme(422, code, "Message de l'API pour l'employé.")));

        var r = ouverture
            ? await api.OuvrirCaisseAsync(Moi, 1_000m, CancellationToken.None)
            : await api.CloturerCaisseAsync(Moi, 1_000m, CancellationToken.None);

        Assert.True(r.Refusee);
        Assert.Equal("Message de l'API pour l'employé.", r.Refus);
    }

    [Fact]
    public async Task Un_refus_de_caisse_inconnu_ou_une_panne_reste_une_exception()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.UnprocessableEntity, Probleme(422, "Autre", "Autre refus.")));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => api.OuvrirCaisseAsync(Moi, 1_000m, CancellationToken.None));
        Assert.Equal("Autre refus.", e.Probleme!.Detail);

        var (api2, _) = Creer(_ => (HttpStatusCode.InternalServerError, ""));
        await Assert.ThrowsAsync<ApiCoreException>(() => api2.LireCaisseAsync(Moi, CancellationToken.None));
    }

    // ---------- Comptes ----------

    private const string CompteAvecPiece =
        "<Compte><NumeroCompte>CPT-0091</NumeroCompte><Titulaire>Akpédjé Houénou</Titulaire><Type>Epargne</Type><Solde>1245000.5</Solde><Bloque>false</Bloque>" +
        "<TypePiece>CarteSejour</TypePiece><PieceFin>4821</PieceFin></Compte>";

    private const string CompteSansPiece =
        "<Compte><NumeroCompte>CPT-0059</NumeroCompte><Titulaire>Coopérative Agricole</Titulaire><Type>Professionnel</Type><Solde>7920000</Solde><Bloque>true</Bloque></Compte>";

    [Fact]
    public async Task Rechercher_les_comptes_envoie_le_texte_et_convertit_la_piece_facultative()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, "<ComptesGuichet>" + CompteAvecPiece + CompteSansPiece + "</ComptesGuichet>"));

        var liste = await api.RechercherComptesAsync(Moi, " Houénou & co ", CancellationToken.None);

        Assert.Equal("/api/guichet/comptes?q=Hou%C3%A9nou%20%26%20co", serveur.Appels.Single().Chemin);
        Assert.Equal(2, liste.Count);
        var a = liste[0];
        Assert.Equal(("CPT-0091", "Akpédjé Houénou", TypeCompteGuichet.Epargne, 1_245_000.5m, StatutCompteGuichet.Actif), (a.Numero, a.Titulaire, a.Type, a.Solde, a.Statut));
        Assert.Equal(new PieceEnregistree(TypePiece.CarteSejour, "4821"), a.Piece);
        Assert.Null(liste[1].Piece);
        Assert.Equal(StatutCompteGuichet.Bloque, liste[1].Statut);
        Assert.Equal(TypeCompteGuichet.Professionnel, liste[1].Type);
    }

    [Fact]
    public async Task Le_depot_initial_attendu_est_lu_quand_il_est_present_et_nul_quand_il_est_absent()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.OK,
            "<ComptesGuichet><Compte><NumeroCompte>CPT-0150</NumeroCompte><Titulaire>Amavi Kpossou</Titulaire><Type>Courant</Type><Solde>0</Solde><Bloque>false</Bloque>"
            + "<DepotInitialAttendu>150000.50</DepotInitialAttendu></Compte>" + CompteAvecPiece + "</ComptesGuichet>"));

        var liste = await api.RechercherComptesAsync(Moi, null, CancellationToken.None);

        Assert.Equal(150_000.50m, liste[0].DepotInitialAttendu);
        Assert.Null(liste[1].DepotInitialAttendu);
    }

    [Fact]
    public async Task Rechercher_sans_texte_ne_met_pas_de_parametre_et_une_liste_vide_est_acceptee()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, "<ComptesGuichet />"));
        Assert.Empty(await api.RechercherComptesAsync(Moi, "  ", CancellationToken.None));
        Assert.Equal("/api/guichet/comptes", serveur.Appels.Single().Chemin);
    }

    [Fact]
    public async Task Lire_un_compte_et_404_donne_null()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, CompteAvecPiece));
        var c = await api.LireCompteAsync(Moi, "CPT-0091", CancellationToken.None);
        Assert.Equal("/api/guichet/comptes/CPT-0091", serveur.Appels.Single().Chemin);
        Assert.Equal("CPT-0091", c!.Numero);

        var (introuvable, _) = Creer(_ => (HttpStatusCode.NotFound, ""));
        Assert.Null(await introuvable.LireCompteAsync(Moi, "CPT-9999", CancellationToken.None));
    }

    // ---------- Opérations ----------

    private static DemandeOperation Depot(string? motif = null) =>
        new(Cle, "CPT-0091", SensGuichet.Depot, 150_000m, motif, new PiecePresentee(TypePiece.Passeport, "AB123456"));

    private static DemandeOperation Retrait() =>
        new(Cle, "CPT-0091", SensGuichet.Retrait, 200_000m, null, new PiecePresentee(TypePiece.CarteConsulaire, "AB123456"));

    [Fact]
    public async Task Un_retrait_envoie_la_piece_et_l_operation_executee_est_convertie()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.Created, "<ResultatOperation><Reference>GUI-24109</Reference><Statut>Executee</Statut><NouveauSolde>1045000</NouveauSolde></ResultatOperation>"));

        var r = await api.EnregistrerAsync(Moi, Retrait(), CancellationToken.None);

        var appel = serveur.Appels.Single();
        Assert.Equal("/api/guichet/operations", appel.Chemin);
        Assert.Contains($"<Cle>{Cle}</Cle>", appel.Corps);
        Assert.Contains("<NumeroCompte>CPT-0091</NumeroCompte>", appel.Corps);
        Assert.Contains("<Sens>Retrait</Sens>", appel.Corps);
        Assert.Contains("<Montant>200000</Montant>", appel.Corps);
        Assert.Contains("<Piece><Type>CarteConsulaire</Type><Numero>AB123456</Numero></Piece>", appel.Corps);
        Assert.Equal(new ResultatOperation(IssueOperation.Executee, "GUI-24109", 1_045_000m), r);
    }

    [Fact]
    public async Task Un_depot_n_envoie_pas_la_piece_et_au_dela_du_seuil_il_est_en_attente()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.Created, "<ResultatOperation><Reference>GUI-24110</Reference><Statut>EnAttente</Statut><NouveauSolde>1245000</NouveauSolde></ResultatOperation>"));

        var r = await api.EnregistrerAsync(Moi, Depot("Recette hebdomadaire de la pharmacie"), CancellationToken.None);

        Assert.DoesNotContain("<Piece>", serveur.Appels.Single().Corps);
        Assert.Contains("<Motif>Recette hebdomadaire de la pharmacie</Motif>", serveur.Appels.Single().Corps);
        Assert.Equal(IssueOperation.EnAttente, r.Issue);
        Assert.Equal(1_245_000m, r.NouveauSolde);
    }

    [Fact]
    public async Task Le_rejeu_200_donne_le_meme_resultat_que_la_creation_201()
    {
        const string xml = "<ResultatOperation><Reference>GUI-24109</Reference><Statut>Executee</Statut><NouveauSolde>1045000</NouveauSolde></ResultatOperation>";
        var (creation, _) = Creer(_ => (HttpStatusCode.Created, xml));
        var (rejeu, _) = Creer(_ => (HttpStatusCode.OK, xml));

        var a = await creation.EnregistrerAsync(Moi, Retrait(), CancellationToken.None);
        var b = await rejeu.EnregistrerAsync(Moi, Retrait(), CancellationToken.None);

        Assert.Equal(a, b);
    }

    [Fact]
    public async Task Compte_introuvable_donne_Introuvable()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.NotFound, ""));
        Assert.Equal(IssueOperation.Introuvable, (await api.EnregistrerAsync(Moi, Depot(), CancellationToken.None)).Issue);
    }

    [Theory]
    [InlineData("CaisseFermee")]
    [InlineData("CaisseCloturee")]
    public async Task Caisse_fermee_donne_l_issue_CaisseFermee_avec_le_detail(string code)
    {
        var (api, _) = Creer(_ => (HttpStatusCode.UnprocessableEntity, Probleme(422, code, "Ouvrez la caisse.")));
        var r = await api.EnregistrerAsync(Moi, Depot(), CancellationToken.None);
        Assert.Equal(new ResultatOperation(IssueOperation.CaisseFermee, Refus: "Ouvrez la caisse."), r);
    }

    [Theory]
    [InlineData("CleUtilisee")]
    [InlineData("CompteBloque")]
    [InlineData("PieceNonConforme")]
    [InlineData("SoldeInsuffisant")]
    public async Task Les_autres_refus_connus_donnent_Refusee_avec_le_detail(string code)
    {
        var (api, _) = Creer(_ => (HttpStatusCode.UnprocessableEntity, Probleme(422, code, "Détail pour " + code)));
        var r = await api.EnregistrerAsync(Moi, Retrait(), CancellationToken.None);
        Assert.Equal(new ResultatOperation(IssueOperation.Refusee, Refus: "Détail pour " + code), r);
    }

    [Fact]
    public async Task Un_422_inconnu_une_validation_400_ou_une_panne_restent_des_exceptions()
    {
        var (inconnu, _) = Creer(_ => (HttpStatusCode.UnprocessableEntity, Probleme(422, "Nouveau", "Refus récent.")));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => inconnu.EnregistrerAsync(Moi, Depot(), CancellationToken.None));
        Assert.True(e.EstRefusMetier);

        var (validation, _) = Creer(_ => (HttpStatusCode.BadRequest, ""));
        Assert.Equal(HttpStatusCode.BadRequest, (await Assert.ThrowsAsync<ApiCoreException>(() => validation.EnregistrerAsync(Moi, Depot(), CancellationToken.None))).Statut);

        var (panne, _) = Creer(_ => (HttpStatusCode.ServiceUnavailable, ""));
        Assert.True((await Assert.ThrowsAsync<ApiCoreException>(() => panne.EnregistrerAsync(Moi, Depot(), CancellationToken.None))).EstIndisponible);
    }
}
