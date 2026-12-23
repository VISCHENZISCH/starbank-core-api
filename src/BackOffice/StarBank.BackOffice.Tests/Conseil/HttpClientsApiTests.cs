using System.Net;
using System.Text;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Conseil.ApiCore;

namespace StarBank.BackOffice.Tests.Conseil;

/// <summary>HttpClientsApi face à un faux serveur qui renvoie du XML tel que l'API Core l'émet.</summary>
public class HttpClientsApiTests
{
    private static readonly Acteur Moi = new(Guid.Parse("00000000-0000-4000-8000-0000000000a1"), "conseiller.02");
    private static readonly Guid Client = Guid.Parse("00000000-0000-4000-8000-0000000000c1");
    private static readonly Guid Cle = Guid.Parse("5b0d7c10-0000-4000-8000-000000000002");
    private const string Motif = "Demande du client, vérifiée par téléphone ce matin.";

    private static readonly DateTimeOffset Maintenant = new(2026, 12, 19, 23, 30, 0, TimeSpan.Zero);

    private sealed class HorlogeFixe(DateTimeOffset maintenant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => maintenant;
    }

    private sealed record Appel(HttpMethod Methode, string Chemin, string Corps, string? Cle);

    private sealed class FauxServeur(Func<Appel, (HttpStatusCode, string)> reponse) : HttpMessageHandler
    {
        public List<Appel> Appels { get; } = [];
        public Appel Dernier => Appels.Last();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            var corps = requete.Content is null ? "" : await requete.Content.ReadAsStringAsync(ct);
            var cle = requete.Headers.TryGetValues("Idempotency-Key", out var v) ? v.Single() : null;
            var appel = new Appel(requete.Method, requete.RequestUri!.PathAndQuery, corps, cle);
            Appels.Add(appel);
            var (statut, xml) = reponse(appel);
            return new HttpResponseMessage(statut) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") };
        }
    }

    private static (HttpClientsApi Api, FauxServeur Serveur) Creer(HttpStatusCode statut, string xml)
    {
        var serveur = new FauxServeur(_ => (statut, xml));
        return (new HttpClientsApi(new HttpClient(serveur) { BaseAddress = new Uri("https://api-core.test/") }, new HorlogeFixe(Maintenant)), serveur);
    }

    private static string Probleme(int statut, string? code, string detail, string extensions = "") =>
        $"""<problem xmlns="urn:ietf:rfc:7807"><title>Refus</title><status>{statut}</status><detail>{detail}</detail>{(code is null ? "" : $"<code>{code}</code>")}{extensions}</problem>""";

    /// <summary>Contenu (sans l'élément englobant) d'un résumé de client.</summary>
    private const string ClientInterne =
        """
        <Id>00000000-0000-4000-8000-0000000000c1</Id><Prenom>Akpédjé</Prenom><Nom>Houénou</Nom><Type>Particulier</Type>
        <NumeroClient>CLI-000231</NumeroClient><NombreComptes>2</NombreComptes><Encours>4725000.50</Encours><Acces>Gele</Acces>
        <DerniereOperation>2026-12-19T22:10:00Z</DerniereOperation>
        """;

    private const string ClientXml = "<Client>" + ClientInterne + "</Client>";

    // ---------- Lecture ----------

    [Fact]
    public async Task Lister_le_portefeuille_envoie_filtre_recherche_et_page_puis_convertit()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK,
            $"""
            <PortefeuilleClients><Resume><Clients>42</Clients><NouveauxClientsMois>3</NouveauxClientsMois><Encours>9000000</Encours>
            <VariationEncoursMensuellePourcent>-1.25</VariationEncoursMensuellePourcent><ComptesOuvertsMois>5</ComptesOuvertsMois>
            <ComptesEpargneOuvertsMois>2</ComptesEpargneOuvertsMois><AccesEnLigneActifs>30</AccesEnLigneActifs><DemandesAccesEnAttente>4</DemandesAccesEnAttente></Resume>
            <Clients>{ClientXml}<Client><Id>00000000-0000-4000-8000-0000000000c2</Id><Nom>Pharmacie du Port</Nom><Type>Professionnel</Type>
            <NumeroClient>CLI-000300</NumeroClient><NombreComptes>1</NombreComptes><Encours>0</Encours><Acces>SansAcces</Acces></Client></Clients>
            <Total>42</Total><Page>2</Page><Taille>10</Taille></PortefeuilleClients>
            """);

        var p = await api.ListerPortefeuilleAsync(Moi.Id, new RechercheClients(FiltreClients.AccesGele, "Hou énou", 2, 10), CancellationToken.None);

        Assert.Equal(HttpMethod.Get, serveur.Dernier.Methode);
        Assert.Equal($"/api/conseillers/{Moi.Id}/clients?filtre=AccesGele&q=Hou%20%C3%A9nou&page=2&taille=10", serveur.Dernier.Chemin);
        Assert.Equal((42, 3, 9_000_000m, -1.25m, 5, 2, 30, 4),
            (p.Resume.Clients, p.Resume.NouveauxClientsMois, p.Resume.Encours, p.Resume.VariationEncoursMensuellePourcent,
             p.Resume.ComptesOuvertsMois, p.Resume.ComptesEpargneOuvertsMois, p.Resume.AccesEnLigneActifs, p.Resume.DemandesAccesEnAttente));
        Assert.Equal((42, 2, 10), (p.Total, p.Page, p.Taille));
        var c = p.Clients[0];
        Assert.Equal((Client, "Akpédjé Houénou", TypeClient.Particulier, "CLI-000231", 2, 4_725_000.50m, AccesEnLigne.Gele),
            (c.Id, c.NomComplet, c.Type, c.NumeroClient, c.NombreComptes, c.Encours, c.Acces));
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 22, 10, 0, TimeSpan.Zero), c.DerniereOperation);
        Assert.Equal("Pharmacie du Port", p.Clients[1].NomComplet); // prénom absent : raison sociale seule
        Assert.Equal(TypeClient.Professionnel, p.Clients[1].Type);
        Assert.Equal(AccesEnLigne.SansAcces, p.Clients[1].Acces);
        Assert.Null(p.Clients[1].DerniereOperation);
    }

    [Fact]
    public async Task Lister_le_portefeuille_sans_recherche_n_envoie_pas_q_et_l_administrateur_passe_l_identifiant_nul()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK,
            "<PortefeuilleClients><Resume /><Clients /><Total>0</Total><Page>1</Page><Taille>20</Taille></PortefeuilleClients>");

        var p = await api.ListerPortefeuilleAsync(Guid.Empty, new RechercheClients(FiltreClients.Tous, "  ", 1, 20), CancellationToken.None);

        Assert.Equal("/api/conseillers/00000000-0000-0000-0000-000000000000/clients?filtre=Tous&page=1&taille=20", serveur.Dernier.Chemin);
        Assert.Empty(p.Clients);
    }

    [Fact]
    public async Task Compter_les_demandes_en_attente()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK, "<NombreDemandes><Nombre>7</Nombre></NombreDemandes>");

        Assert.Equal(7, await api.DemandesAccesEnAttenteAsync(Moi.Id, CancellationToken.None));
        Assert.Equal($"/api/conseillers/{Moi.Id}/demandes-acces/nombre", serveur.Dernier.Chemin);
    }

    [Fact]
    public async Task Lire_la_fiche_convertit_comptes_operations_acces_coordonnees_et_journal()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK,
            $"""
            <FicheClient>{ClientXml}<ClientDepuis>2024-03-18</ClientDepuis><IdentiteVerifieeLe>2024-03-18</IdentiteVerifieeLe>
            <Comptes>
              <Compte><Numero>CPT-0091</Numero><Intitule>Compte courant</Intitule><Type>Courant</Type><Solde>1245000</Solde><Statut>Actif</Statut><OuvertLe>2024-03-18</OuvertLe></Compte>
              <Compte><Numero>CPT-0092</Numero><Intitule>Épargne</Intitule><Type>Epargne</Type><Solde>0</Solde><Statut>Bloque</Statut><OuvertLe>2026-12-19</OuvertLe><DepotInitialAttendu>150000</DepotInitialAttendu></Compte>
            </Comptes>
            <Operations><Operation><Libelle>Dépôt guichet</Libelle><Date>2026-12-19T22:10:00Z</Date><Compte>CPT-0091</Compte><Montant>25000</Montant><Sens>Credit</Sens></Operation></Operations>
            <Acces><Etat>Gele</Etat><ActiveLe>2025-01-05</ActiveLe><DoubleAuthentification>true</DoubleAuthentification></Acces>
            <Coordonnees><Telephone>+229 01 97 45 45 12</Telephone><Email>a@mail.bj</Email><Adresse>Cotonou, Haie Vive</Adresse><DateNaissance>1988-04-02</DateNaissance></Coordonnees>
            <ConseillerReferent>Rachida Bello</ConseillerReferent>
            <Journal><Evenement><Quand>2026-12-19T21:00:00Z</Quand><Auteur>conseiller.02</Auteur><Action>Consultation de la fiche</Action><Sensible>true</Sensible></Evenement></Journal>
            </FicheClient>
            """);

        var f = (await api.LireFicheAsync(Moi, Client, CancellationToken.None))!;

        Assert.Equal($"/api/conseillers/{Moi.Id}/clients/{Client}", serveur.Dernier.Chemin);
        Assert.Equal(new DateOnly(2024, 3, 18), f.ClientDepuis);
        Assert.Equal(new DateOnly(2024, 3, 18), f.IdentiteVerifieeLe);
        Assert.Equal(2, f.Comptes.Count);
        Assert.Equal(("CPT-0092", TypeCompte.Epargne, StatutCompte.Bloque, new DateOnly(2026, 12, 19)),
            (f.Comptes[1].Numero, f.Comptes[1].Type, f.Comptes[1].Statut, f.Comptes[1].OuvertLe));
        Assert.Equal(("Dépôt guichet", SensMouvement.Credit, 25_000m), (f.Operations[0].Libelle, f.Operations[0].Sens, f.Operations[0].Montant));
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 22, 10, 0, TimeSpan.Zero), f.Operations[0].Date);
        Assert.Equal((AccesEnLigne.Gele, new DateOnly(2025, 1, 5), true), (f.Acces.Etat, f.Acces.ActiveLe, f.Acces.DoubleAuthentification));
        Assert.Null(f.Acces.DerniereConnexion); // absente : la vue reste tolérante
        Assert.Equal(new CoordonneesClient("+229 01 97 45 45 12", "a@mail.bj", "Cotonou, Haie Vive"), f.Coordonnees);
        Assert.Equal("Rachida Bello", f.ConseillerReferent);
        Assert.Equal(("conseiller.02", "Consultation de la fiche", true), (f.Journal[0].Auteur, f.Journal[0].Action, f.Journal[0].Sensible));
    }

    [Fact]
    public async Task Lire_une_fiche_hors_portefeuille_donne_null()
    {
        var (api, _) = Creer(HttpStatusCode.NotFound, Probleme(404, null, "Client introuvable."));
        Assert.Null(await api.LireFicheAsync(Moi, Client, CancellationToken.None));
    }

    [Fact]
    public async Task Lister_les_comptes_envoie_type_statut_recherche_et_page()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK,
            """
            <PortefeuilleComptes><Resume><Comptes>9</Comptes><Encours>12000000.5</Encours><Courants>5</Courants><Epargnes>3</Epargnes><Professionnels>1</Professionnels><Bloques>2</Bloques></Resume>
            <Comptes><Compte><Numero>CPT-0091</Numero><Intitule>Courant</Intitule><Type>Professionnel</Type><Solde>1245000</Solde><Statut>Bloque</Statut><OuvertLe>2024-03-18</OuvertLe>
            <ClientId>00000000-0000-4000-8000-0000000000c1</ClientId><Titulaire>Akpédjé Houénou</Titulaire><NumeroClient>CLI-000231</NumeroClient></Compte></Comptes>
            <Total>9</Total><Page>1</Page><Taille>20</Taille></PortefeuilleComptes>
            """);

        var p = await api.ListerComptesAsync(Moi.Id, new RechercheComptes(TypeCompte.Professionnel, StatutCompte.Bloque, "CPT", 1, 20), CancellationToken.None);

        Assert.Equal($"/api/conseillers/{Moi.Id}/comptes?page=1&taille=20&q=CPT&type=Professionnel&statut=Bloque", serveur.Dernier.Chemin);
        Assert.Equal((9, 12_000_000.5m, 5, 3, 1, 2), (p.Resume.Comptes, p.Resume.Encours, p.Resume.Courants, p.Resume.Epargnes, p.Resume.Professionnels, p.Resume.Bloques));
        var c = p.Comptes.Single();
        Assert.Equal(("CPT-0091", TypeCompte.Professionnel, StatutCompte.Bloque, new DateOnly(2024, 3, 18), Client, "Akpédjé Houénou", "CLI-000231"),
            (c.Numero, c.Type, c.Statut, c.OuvertLe, c.ClientId, c.Titulaire, c.NumeroClient));
        Assert.Null(c.DerniereOperation);
    }

    [Fact]
    public async Task Lister_les_comptes_sans_filtre_n_envoie_ni_type_ni_statut()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK, "<PortefeuilleComptes><Resume /><Comptes /><Total>0</Total><Page>1</Page><Taille>20</Taille></PortefeuilleComptes>");
        await api.ListerComptesAsync(Moi.Id, new RechercheComptes(null, null, null, 1, 20), CancellationToken.None);
        Assert.Equal($"/api/conseillers/{Moi.Id}/comptes?page=1&taille=20", serveur.Dernier.Chemin);
    }

    [Fact]
    public async Task Lire_un_compte_convertit_titulaire_et_operations_et_404_donne_null()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK,
            $"""
            <DetailCompte><Compte><Numero>CPT-0091</Numero><Type>Courant</Type><Solde>10</Solde><Statut>Actif</Statut><OuvertLe>2024-03-18</OuvertLe>
            <ClientId>00000000-0000-4000-8000-0000000000c1</ClientId><Titulaire>Akpédjé Houénou</Titulaire><NumeroClient>CLI-000231</NumeroClient></Compte>
            <Titulaire>{ClientInterne}</Titulaire>
            <Operations><Operation><Libelle>Retrait</Libelle><Date>2026-12-19T10:00:00</Date><Compte>CPT-0091</Compte><Montant>5</Montant><Sens>Debit</Sens></Operation></Operations></DetailCompte>
            """);

        var d = (await api.LireCompteAsync(Moi, "CPT 0091/é", CancellationToken.None))!;

        Assert.Equal($"/api/conseillers/{Moi.Id}/comptes/CPT%200091%2F%C3%A9", serveur.Dernier.Chemin);
        Assert.Equal("Akpédjé Houénou", d.Titulaire.NomComplet);
        Assert.Equal(SensMouvement.Debit, d.Operations.Single().Sens);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero), d.Operations[0].Date); // sans fuseau : lue en UTC

        var (inconnu, _) = Creer(HttpStatusCode.NotFound, Probleme(404, null, "Compte introuvable."));
        Assert.Null(await inconnu.LireCompteAsync(Moi, "CPT-0001", CancellationToken.None));
    }

    [Fact]
    public async Task Lister_les_acces_envoie_l_etat_et_convertit_demandes_et_acces()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK,
            $"""
            <PortefeuilleAcces><Actifs>30</Actifs><Geles>2</Geles>
            <Demandes><Demande><Id>00000000-0000-4000-8000-0000000000d1</Id><Client>{ClientInterne}</Client>
              <Recue>2026-12-19T08:00:00Z</Recue><Canal>Agence</Canal><IdentiteVerifiee>true</IdentiteVerifiee></Demande></Demandes>
            <Acces><Acces><Client>{ClientInterne}</Client><DerniereConnexion>2026-12-18T12:00:00Z</DerniereConnexion><DoubleAuthentification>true</DoubleAuthentification></Acces></Acces>
            <Total>2</Total><Page>1</Page><Taille>20</Taille></PortefeuilleAcces>
            """);

        var p = await api.ListerAccesAsync(Moi.Id, new RechercheAcces(FiltreAcces.Geles, "hou", 1, 20), CancellationToken.None);

        Assert.Equal($"/api/conseillers/{Moi.Id}/acces-en-ligne?etat=Geles&q=hou&page=1&taille=20", serveur.Dernier.Chemin);
        Assert.Equal((30, 2, 2), (p.Actifs, p.Geles, p.Total));
        Assert.Equal(("Agence", true, new DateTimeOffset(2026, 12, 19, 8, 0, 0, TimeSpan.Zero)),
            (p.Demandes[0].Canal, p.Demandes[0].IdentiteVerifiee, p.Demandes[0].Recue));
        Assert.Equal(Guid.Parse("00000000-0000-4000-8000-0000000000d1"), p.Demandes[0].Id);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero), p.Acces[0].DerniereConnexion);
        Assert.True(p.Acces[0].DoubleAuthentification);
    }

    [Fact]
    public async Task Une_derniere_connexion_absente_reste_nulle()
    {
        var (api, _) = Creer(HttpStatusCode.OK,
            $"<PortefeuilleAcces><Actifs>1</Actifs><Geles>0</Geles><Demandes /><Acces><Acces><Client>{ClientInterne}</Client><DoubleAuthentification>false</DoubleAuthentification></Acces></Acces><Total>1</Total><Page>1</Page><Taille>20</Taille></PortefeuilleAcces>");
        var p = await api.ListerAccesAsync(Moi.Id, new RechercheAcces(FiltreAcces.Actifs, null, 1, 20), CancellationToken.None);
        Assert.Null(p.Acces[0].DerniereConnexion);
    }

    // ---------- Accès en ligne ----------

    [Theory]
    [InlineData(DecisionAcces.Geler, "gel")]
    [InlineData(DecisionAcces.Reactiver, "reactivation")]
    public async Task Geler_ou_reactiver_envoie_le_motif_a_la_bonne_route(DecisionAcces decision, string route)
    {
        var (api, serveur) = Creer(HttpStatusCode.OK, "<AccesEnLigneClient><Etat>Gele</Etat><DoubleAuthentification>false</DoubleAuthentification></AccesEnLigneClient>");

        var r = await api.ChangerAccesEnLigneAsync(Moi, Client, decision, Motif, CancellationToken.None);

        Assert.Equal(ResultatAcces.Fait, r);
        Assert.Equal(HttpMethod.Post, serveur.Dernier.Methode);
        Assert.Equal($"/api/clients/{Client}/acces-en-ligne/{route}", serveur.Dernier.Chemin);
        Assert.Contains("<DecisionAcces>", serveur.Dernier.Corps);
        Assert.Contains($"<Motif>{Motif}</Motif>", serveur.Dernier.Corps);
    }

    [Fact]
    public async Task Changer_l_acces_404_est_introuvable_et_409_avec_code_est_sans_effet()
    {
        var (introuvable, _) = Creer(HttpStatusCode.NotFound, Probleme(404, null, "Client introuvable."));
        Assert.Equal(ResultatAcces.Introuvable, await introuvable.ChangerAccesEnLigneAsync(Moi, Client, DecisionAcces.Geler, Motif, CancellationToken.None));

        var (dejaGele, _) = Creer(HttpStatusCode.Conflict, Probleme(409, "AccesDejaGele", "Déjà gelé."));
        Assert.Equal(ResultatAcces.SansEffet, await dejaGele.ChangerAccesEnLigneAsync(Moi, Client, DecisionAcces.Geler, Motif, CancellationToken.None));
    }

    [Fact]
    public async Task Un_409_sans_code_ou_un_500_restent_une_erreur_de_l_api()
    {
        var (conflit, _) = Creer(HttpStatusCode.Conflict, Probleme(409, null, "La ressource a été modifiée."));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => conflit.ChangerAccesEnLigneAsync(Moi, Client, DecisionAcces.Geler, Motif, CancellationToken.None));
        Assert.Equal(HttpStatusCode.Conflict, e.Statut);

        var (panne, _) = Creer(HttpStatusCode.InternalServerError, "<problem />");
        await Assert.ThrowsAsync<ApiCoreException>(() => panne.EnvoyerNouveauCodeAsync(Moi, Client, CancellationToken.None));
    }

    [Theory]
    [InlineData(DecisionDemande.Activer, "activation")]
    [InlineData(DecisionDemande.Refuser, "refus")]
    public async Task Traiter_une_demande_envoie_le_motif_a_la_bonne_route(DecisionDemande decision, string route)
    {
        var id = Guid.Parse("00000000-0000-4000-8000-0000000000d1");
        var (api, serveur) = Creer(HttpStatusCode.OK,
            $"<DemandeTraitee><Id>{id}</Id><ClientId>{Client}</ClientId><Statut>Activee</Statut><TraiteeLe>2026-12-19T10:00:00Z</TraiteeLe></DemandeTraitee>");

        Assert.Equal(ResultatAcces.Fait, await api.TraiterDemandeAccesAsync(Moi, id, decision, Motif, CancellationToken.None));
        Assert.Equal($"/api/demandes-acces/{id}/{route}", serveur.Dernier.Chemin);
        Assert.Contains($"<Motif>{Motif}</Motif>", serveur.Dernier.Corps);
    }

    [Fact]
    public async Task Traiter_une_demande_deja_traitee_est_sans_effet_et_inconnue_introuvable_et_sans_e_mail_est_un_refus_de_l_api()
    {
        var id = Guid.NewGuid();
        var (deja, _) = Creer(HttpStatusCode.Conflict, Probleme(409, "DemandeDejaTraitee", "Déjà traitée."));
        Assert.Equal(ResultatAcces.SansEffet, await deja.TraiterDemandeAccesAsync(Moi, id, DecisionDemande.Refuser, Motif, CancellationToken.None));

        var (inconnue, _) = Creer(HttpStatusCode.NotFound, Probleme(404, null, "Demande introuvable."));
        Assert.Equal(ResultatAcces.Introuvable, await inconnue.TraiterDemandeAccesAsync(Moi, id, DecisionDemande.Activer, Motif, CancellationToken.None));

        var (sansCourriel, _) = Creer(HttpStatusCode.UnprocessableEntity, Probleme(422, "CourrielManquant", "Ce client n'a pas d'adresse e-mail pour recevoir le code."));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => sansCourriel.TraiterDemandeAccesAsync(Moi, id, DecisionDemande.Activer, Motif, CancellationToken.None));
        Assert.True(e.EstRefusMetier);
        Assert.Equal("Ce client n'a pas d'adresse e-mail pour recevoir le code.", e.Probleme!.Detail);
    }

    [Fact]
    public async Task Nouveau_code_sans_corps_et_409_acces_non_actif_sans_effet()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK, "<NouveauCodeEnvoye><EnvoyeLe>2026-12-19T10:00:00Z</EnvoyeLe><Courriel>e****@test.bj</Courriel></NouveauCodeEnvoye>");
        Assert.Equal(ResultatAcces.Fait, await api.EnvoyerNouveauCodeAsync(Moi, Client, CancellationToken.None));
        Assert.Equal($"/api/clients/{Client}/acces-en-ligne/nouveau-code", serveur.Dernier.Chemin);
        Assert.Equal("", serveur.Dernier.Corps);

        var (gele, _) = Creer(HttpStatusCode.Conflict, Probleme(409, "AccesNonActif", "Accès non actif."));
        Assert.Equal(ResultatAcces.SansEffet, await gele.EnvoyerNouveauCodeAsync(Moi, Client, CancellationToken.None));
        var (inconnu, _) = Creer(HttpStatusCode.NotFound, Probleme(404, null, "Client introuvable."));
        Assert.Equal(ResultatAcces.Introuvable, await inconnu.EnvoyerNouveauCodeAsync(Moi, Client, CancellationToken.None));
    }

    // ---------- Coordonnées ----------

    [Fact]
    public async Task Modifier_les_coordonnees_envoie_un_put_et_omet_l_email_vide()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK,
            "<CoordonneesModifiees><Coordonnees><Telephone>+229 01 97 45 45 12</Telephone></Coordonnees><ChampsChanges><Champ>téléphone</Champ></ChampsChanges></CoordonneesModifiees>");

        var r = await api.ModifierCoordonneesAsync(Moi, Client, new CoordonneesClient("+229 01 97 45 45 12", "", "Cotonou, Haie Vive"), Motif, CancellationToken.None);

        Assert.Equal(ResultatAcces.Fait, r);
        Assert.Equal(HttpMethod.Put, serveur.Dernier.Methode);
        Assert.Equal($"/api/clients/{Client}/coordonnees", serveur.Dernier.Chemin);
        Assert.Contains("<ModificationCoordonnees>", serveur.Dernier.Corps);
        Assert.Contains("<Telephone>+229 01 97 45 45 12</Telephone>", serveur.Dernier.Corps);
        Assert.Contains("<Adresse>Cotonou, Haie Vive</Adresse>", serveur.Dernier.Corps);
        Assert.DoesNotContain("<Email", serveur.Dernier.Corps);
        Assert.Contains($"<Motif>{Motif}</Motif>", serveur.Dernier.Corps);
    }

    [Fact]
    public async Task Modifier_les_coordonnees_409_inchangees_est_sans_effet_et_404_introuvable()
    {
        var coordonnees = new CoordonneesClient("+229 01 97 45 45 12", "a@mail.bj", "Cotonou");
        var (inchangees, _) = Creer(HttpStatusCode.Conflict, Probleme(409, "CoordonneesInchangees", "Rien ne change."));
        Assert.Equal(ResultatAcces.SansEffet, await inchangees.ModifierCoordonneesAsync(Moi, Client, coordonnees, Motif, CancellationToken.None));
        var (doublon, _) = Creer(HttpStatusCode.Conflict, Probleme(409, "Doublon", "Un client existe déjà avec ce même champ."));
        Assert.Equal(ResultatAcces.Doublon, await doublon.ModifierCoordonneesAsync(Moi, Client, coordonnees, Motif, CancellationToken.None));
        var (inconnu, _) = Creer(HttpStatusCode.NotFound, Probleme(404, null, "Client introuvable."));
        Assert.Equal(ResultatAcces.Introuvable, await inconnu.ModifierCoordonneesAsync(Moi, Client, coordonnees, Motif, CancellationToken.None));
    }

    // ---------- Ouverture d'un compte ----------

    private static DemandeOuverture Ouverture(OrigineDepot origine = OrigineDepot.Especes, TypeCompte type = TypeCompte.Epargne, string? justificatif = null) =>
        new(Cle, Client, type, "Épargne projet", "XOF", 50_000.50m, origine, "CPT-0091", justificatif, Motif);

    [Fact]
    public async Task Ouvrir_un_compte_envoie_la_cle_d_idempotence_et_le_corps_complet()
    {
        var (api, serveur) = Creer(HttpStatusCode.Created, "<Compte><Id>00000000-0000-4000-8000-0000000000e1</Id><NumeroCompte>CPT-0200</NumeroCompte><Type>Epargne</Type></Compte>");

        var r = await api.OuvrirCompteAsync(Moi, Ouverture(), CancellationToken.None);

        Assert.Equal((IssueOuverture.Ouvert, "CPT-0200", null), (r.Issue, r.Numero, r.Refus));
        Assert.Equal(HttpMethod.Post, serveur.Dernier.Methode);
        Assert.Equal("/api/comptes", serveur.Dernier.Chemin);
        Assert.Equal(Cle.ToString(), serveur.Dernier.Cle);
        var corps = serveur.Dernier.Corps;
        Assert.Contains("<OuvertureCompte>", corps);
        Assert.Contains($"<ClientId>{Client}</ClientId>", corps);
        Assert.Contains("<Type>Epargne</Type>", corps);
        Assert.Contains("<Devise>XOF</Devise>", corps);
        Assert.Contains("<Intitule>Épargne projet</Intitule>", corps);
        Assert.Contains("<DepotInitial>50000.50</DepotInitial>", corps);
        Assert.Contains("<Origine>Especes</Origine>", corps);
        Assert.DoesNotContain("CompteSource", corps); // espèces : aucun compte source
        Assert.DoesNotContain("Justificatif", corps);
        Assert.Contains($"<Motif>{Motif}</Motif>", corps);
    }

    [Fact]
    public async Task Ouvrir_un_compte_par_virement_envoie_le_compte_source_et_un_professionnel_son_justificatif()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK, "<Compte><NumeroCompte>CPT-0200</NumeroCompte></Compte>");

        await api.OuvrirCompteAsync(Moi, Ouverture(OrigineDepot.Virement, TypeCompte.Professionnel, "RB/COT/23 B 12345"), CancellationToken.None);

        Assert.Contains("<Origine>Virement</Origine>", serveur.Dernier.Corps);
        Assert.Contains("<CompteSource>CPT-0091</CompteSource>", serveur.Dernier.Corps);
        Assert.Contains("<Type>Professionnel</Type>", serveur.Dernier.Corps);
        Assert.Contains("<Justificatif>RB/COT/23 B 12345</Justificatif>", serveur.Dernier.Corps);
    }

    [Fact]
    public async Task Ouvrir_un_compte_correspondance_des_erreurs()
    {
        var (introuvable, _) = Creer(HttpStatusCode.NotFound, Probleme(404, null, "Client introuvable."));
        Assert.Equal(IssueOuverture.Introuvable, (await introuvable.OuvrirCompteAsync(Moi, Ouverture(), CancellationToken.None)).Issue);

        var (refus, _) = Creer(HttpStatusCode.UnprocessableEntity, Probleme(422, "SoldeInsuffisant", "Solde insuffisant sur le compte CPT-0091."));
        var r = await refus.OuvrirCompteAsync(Moi, Ouverture(OrigineDepot.Virement), CancellationToken.None);
        Assert.Equal((IssueOuverture.Refuse, "Solde insuffisant sur le compte CPT-0091."), (r.Issue, r.Refus));

        var (invalide, _) = Creer(HttpStatusCode.BadRequest,
            """<problem xmlns="urn:ietf:rfc:7807"><title>Une ou plusieurs erreurs de validation se sont produites.</title><status>400</status><MVC-Errors><DepotInitial>Le dépôt initial doit être compris entre 10000 et 100000000.</DepotInitial><Intitule>Trop long.</Intitule></MVC-Errors></problem>""");
        var v = await invalide.OuvrirCompteAsync(Moi, Ouverture(), CancellationToken.None);
        Assert.Equal(IssueOuverture.Refuse, v.Issue);
        Assert.Contains("Le dépôt initial doit être compris entre 10000 et 100000000.", v.Refus);
        Assert.Contains("Trop long.", v.Refus);

        var (panne, _) = Creer(HttpStatusCode.ServiceUnavailable, "<problem />");
        await Assert.ThrowsAsync<ApiCoreException>(() => panne.OuvrirCompteAsync(Moi, Ouverture(), CancellationToken.None));
    }

    // ---------- Création d'un client ----------

    private static DemandeClient Particulier() => new(Cle, TypeClient.Particulier, "Akpédjé", "Houénou", new DateOnly(1988, 4, 2),
        PieceIdentite.Passeport, "B12345678", null, "+229 01 97 45 45 12", "a@mail.bj", "Cotonou, Haie Vive", TypeCompte.Courant, "XOF");

    [Fact]
    public async Task Creer_un_particulier_envoie_la_cle_la_date_en_texte_et_le_conseiller_et_renvoie_les_numeros()
    {
        var (api, serveur) = Creer(HttpStatusCode.Created,
            """<Client><Id>00000000-0000-4000-8000-0000000000c9</Id><NumeroClient>CLI-000500</NumeroClient><Comptes><Compte><NumeroCompte>CPT-0300</NumeroCompte></Compte></Comptes></Client>""");

        var r = await api.CreerClientAsync(Moi, Particulier(), CancellationToken.None);

        Assert.Equal((IssueCreationClient.Cree, Guid.Parse("00000000-0000-4000-8000-0000000000c9"), "CLI-000500", "CPT-0300"),
            (r.Issue, r.ClientId, r.NumeroClient, r.Compte));
        Assert.Equal(HttpMethod.Post, serveur.Dernier.Methode);
        Assert.Equal("/api/clients", serveur.Dernier.Chemin);
        Assert.Equal(Cle.ToString(), serveur.Dernier.Cle);
        var corps = serveur.Dernier.Corps;
        Assert.Contains("<NouveauClient>", corps);
        Assert.Contains("<Nom>Houénou</Nom>", corps);
        Assert.Contains("<Prenom>Akpédjé</Prenom>", corps);
        Assert.Contains("<DateNaissance>1988-04-02</DateNaissance>", corps);
        Assert.Contains("<TypePiece>Passeport</TypePiece>", corps);
        Assert.Contains("<NumeroPiece>B12345678</NumeroPiece>", corps);
        Assert.DoesNotContain("ConseillerId", corps); // l'API range le client chez le conseiller qui le crée
        Assert.Contains("<Type>Particulier</Type>", corps);
        Assert.Contains("<TypeComptePrincipal>Courant</TypeComptePrincipal>", corps);
        Assert.Contains("<Telephone>+229 01 97 45 45 12</Telephone>", corps);
        Assert.DoesNotContain("Rccm", corps);
    }

    [Fact]
    public async Task Creer_un_professionnel_omet_le_prenom_la_naissance_et_la_piece_et_envoie_le_rccm()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK,
            """<Client><Id>00000000-0000-4000-8000-0000000000c9</Id><NumeroClient>CLI-000501</NumeroClient><Comptes /></Client>""");
        var demande = new DemandeClient(Cle, TypeClient.Professionnel, "", "Pharmacie du Port SARL", null, null, null, "RB/COT/23 B 12345",
            "+229 01 21 30 00 00", null, "Cotonou, Ganhi", TypeCompte.Professionnel, "XOF");

        var r = await api.CreerClientAsync(Moi, demande, CancellationToken.None);

        Assert.Equal(IssueCreationClient.Cree, r.Issue); // 200 : rejeu d'une clé déjà vue, même résultat
        Assert.Null(r.Compte);
        var corps = serveur.Dernier.Corps;
        Assert.DoesNotContain("<Prenom", corps);
        Assert.DoesNotContain("DateNaissance", corps);
        Assert.DoesNotContain("TypePiece", corps);
        Assert.DoesNotContain("NumeroPiece", corps);
        Assert.DoesNotContain("<Email", corps);
        Assert.Contains("<Rccm>RB/COT/23 B 12345</Rccm>", corps);
        Assert.Contains("<TypeComptePrincipal>Professionnel</TypeComptePrincipal>", corps);
    }

    [Fact]
    public async Task Creer_un_client_409_doublon_renvoie_le_client_existant()
    {
        var (api, _) = Creer(HttpStatusCode.Conflict, Probleme(409, "Doublon", "Un client existe déjà avec ce même champ (téléphone).",
            "<champ>téléphone</champ><existantId>00000000-0000-4000-8000-0000000000c1</existantId><existantNumeroClient>CLI-000231</existantNumeroClient>"
            + "<existantPrenom>Akpédjé</existantPrenom><existantNom>Houénou</existantNom><existantType>Particulier</existantType>"
            + "<existantNombreComptes>2</existantNombreComptes><existantEncours>4725000.5</existantEncours><existantAcces>Actif</existantAcces>"));

        var r = await api.CreerClientAsync(Moi, Particulier(), CancellationToken.None);

        Assert.Equal((IssueCreationClient.Doublon, "téléphone"), (r.Issue, r.Champ));
        var e = r.Existant!;
        Assert.Equal((Client, "Akpédjé Houénou", TypeClient.Particulier, "CLI-000231", 2, 4_725_000.5m, AccesEnLigne.Actif),
            (e.Id, e.NomComplet, e.Type, e.NumeroClient, e.NombreComptes, e.Encours, e.Acces));
        Assert.Null(r.ClientId);
    }

    [Fact]
    public async Task Creer_un_client_422_et_400_sont_des_refus_lisibles_et_le_reste_une_erreur()
    {
        var (cleUtilisee, _) = Creer(HttpStatusCode.UnprocessableEntity, Probleme(422, "CleUtilisee", "Cette clé a déjà servi pour la création d'un autre client."));
        var r = await cleUtilisee.CreerClientAsync(Moi, Particulier(), CancellationToken.None);
        Assert.Equal((IssueCreationClient.Refuse, "Cette clé a déjà servi pour la création d'un autre client."), (r.Issue, r.Refus));

        var (invalide, _) = Creer(HttpStatusCode.BadRequest,
            """<problem xmlns="urn:ietf:rfc:7807"><title>Erreurs de validation.</title><status>400</status><MVC-Errors><Telephone>Numéro invalide.</Telephone></MVC-Errors></problem>""");
        var v = await invalide.CreerClientAsync(Moi, Particulier(), CancellationToken.None);
        Assert.Equal((IssueCreationClient.Refuse, "Numéro invalide."), (v.Issue, v.Refus));

        var (interdit, _) = Creer(HttpStatusCode.Forbidden, Probleme(403, null, "Un conseiller ne crée un client que dans son propre portefeuille."));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => interdit.CreerClientAsync(Moi, Particulier(), CancellationToken.None));
        Assert.True(e.EstRefusMetier);

        var (conflitSansCode, _) = Creer(HttpStatusCode.Conflict, Probleme(409, null, "La ressource a été modifiée."));
        await Assert.ThrowsAsync<ApiCoreException>(() => conflitSansCode.CreerClientAsync(Moi, Particulier(), CancellationToken.None));
    }

    [Fact]
    public async Task Une_api_injoignable_donne_une_erreur_de_l_api()
    {
        var api = new HttpClientsApi(new HttpClient(new Injoignable()) { BaseAddress = new Uri("https://api-core.test/") }, new HorlogeFixe(Maintenant));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => api.DemandesAccesEnAttenteAsync(Moi.Id, CancellationToken.None));
        Assert.True(e.EstIndisponible);
    }

    private sealed class Injoignable : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct) =>
            throw new HttpRequestException("réseau coupé");
    }
}
