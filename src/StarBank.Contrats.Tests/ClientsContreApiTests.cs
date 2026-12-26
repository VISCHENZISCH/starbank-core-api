using StarBank.Api.Tests.Infrastructure;
using StarBank.Api.Tests.Transactions;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.ApiCore.Avatars;
using StarBank.BackOffice.Commun.ApiCore.TableauDeBord;
using StarBank.BackOffice.Comptabilite.ApiCore;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Guichet.ApiCore;
using StarBank.BackOffice.RH.ApiCore;
using StarBank.Domain.Enums;
using Caisse = StarBank.Domain.Entities.Caisse;
using Employe = StarBank.Domain.Entities.Employe;
using OrigineDepot = StarBank.BackOffice.Conseil.ApiCore.OrigineDepot;
using TypeClient = StarBank.BackOffice.Conseil.ApiCore.TypeClient;
using TypeCompte = StarBank.BackOffice.Conseil.ApiCore.TypeCompte;
using TypePiece = StarBank.BackOffice.Guichet.ApiCore.TypePiece;

namespace StarBank.Contrats.Tests;

/// <summary>
/// Chaque client HTTP du back-office appelle la vraie API Core (en mémoire, base en mémoire) : adresse, verbe, rôle, paramètres
/// et format. Une route renommée ou un droit retiré côté API fait échouer ces tests avant le déploiement.
/// </summary>
public class ClientsContreApiTests
{
    private const string Motif = "Vérification du contrat entre le back-office et l'API.";
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static async Task<(Employe Employe, HttpClient Http)> ConnecterAsync(UsineApi api, string login, Role role)
    {
        var employe = await api.AjouterEmployeAsync(login, role);
        return (employe, api.CreateClientAvecJeton(await api.ConnexionCompleteAsync(login)));
    }

    [Fact]
    public async Task Authentification()
    {
        await using var api = new UsineApi();
        await api.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var http = new HttpAuthApi(api.CreateClient());

        Assert.Null(await http.ConnexionAsync("guichet.01", "mauvais-mot-de-passe", Ct));
        var defi = await http.ConnexionAsync("guichet.01", UsineApi.MotDePasse, Ct);
        Assert.Equal(EtapesConnexion.Enrolement, defi!.Etape);
        Assert.StartsWith("otpauth://", defi.Enrolement!.Uri);
        Assert.Null(await http.VerifierCodeAsync(defi.Jeton, "000000", Ct));
        var session = await http.VerifierCodeAsync(defi.Jeton, await api.CodeValideAsync("guichet.01"), Ct);
        Assert.Equal(("guichet.01", "Guichetier"), (session!.Employe.Login, session.Employe.Role));

        var connecte = new HttpAuthApi(api.CreateClientAvecJeton(session.Jeton));
        Assert.True(await connecte.VerifierAsync(session.Employe.Id, UsineApi.MotDePasse, Ct));
        Assert.False(await connecte.VerifierAsync(session.Employe.Id, "mauvais-mot-de-passe", Ct));

        Assert.Equal(ResultatChangementMotDePasse.AncienIncorrect, await http.ChangerAsync(session.Jeton, "mauvais-mot-de-passe", "Nouveau-mot-de-passe-2027", Ct));
        Assert.Equal(ResultatChangementMotDePasse.Change, await http.ChangerAsync(session.Jeton, UsineApi.MotDePasse, "Nouveau-mot-de-passe-2027", Ct));
        // Le changement a fermé la session : le même jeton est maintenant refusé, sans erreur affichée.
        Assert.Equal(ResultatChangementMotDePasse.SessionExpiree, await http.ChangerAsync(session.Jeton, UsineApi.MotDePasse, "Encore-un-autre-2027-!", Ct));
        await http.FermerSessionAsync(session.Jeton, Ct);

        // Lien reçu par e-mail : il sert une fois, puis l'API le refuse avec un code que le back-office reconnaît.
        var jeton = StarBank.Application.Employes.LienMotDePasse.Tirer();
        await api.BaseAsync(async db =>
        {
            db.Employes.Single(e => e.Login == "guichet.01")
                .PoserLien(StarBank.Application.Employes.LienMotDePasse.Empreinte(jeton), api.Horloge.GetUtcNow().UtcDateTime);
            return await db.SaveChangesAsync();
        });
        Assert.True(await http.ChoisirAsync(jeton, "Choisi-avec-le-lien-2027", Ct));
        Assert.False(await http.ChoisirAsync(jeton, "Choisi-avec-le-lien-2028", Ct));
    }

    [Fact]
    public async Task Deconnexion()
    {
        await using var api = new UsineApi();
        var (_, http) = await ConnecterAsync(api, "guichet.01", Role.Guichetier);

        await new HttpAuthApi(http).DeconnecterAsync(Ct);

        // Session fermée : le 401 porte le défi « Bearer » que JetonApiHandler reconnaît pour déconnecter l'employé.
        Assert.True(JetonApiHandler.EstJetonRefuse(await http.GetAsync("api/guichet/caisse")));
    }

    [Fact]
    public async Task Avatars()
    {
        await using var api = new UsineApi();
        var (employe, http) = await ConnecterAsync(api, "guichet.01", Role.Guichetier);
        var (avatars, espion) = Espion<IAvatarsApi>.Autour(new HttpAvatarsApi(http));

        Assert.Empty(await avatars.ListerAsync(Ct));
        Assert.Null(await avatars.LirePhotoAsync(employe.Id, Ct));
        await avatars.ChoisirDessinAsync(employe.Id, "calao", Ct);
        Assert.Equal((employe.Id, "calao"), (await avatars.ListerAsync(Ct)).Select(a => (a.EmployeId, a.Dessin)).Single());

        // La plus lourde photo admise par le back-office passe telle quelle.
        byte[] photo = [0xFF, 0xD8, 0xFF, .. new byte[StarBank.Application.Avatars.AvatarService.OctetsMax - 3]];
        await avatars.EnvoyerPhotoAsync(employe.Id, photo, Ct);
        Assert.Null((await avatars.ListerAsync(Ct)).Single().Dessin);
        var lue = await avatars.LirePhotoAsync(employe.Id, Ct);
        Assert.Equal("image/jpeg", lue!.Type);
        Assert.Equal(photo, lue.Contenu);

        var refus = await Assert.ThrowsAsync<ApiCoreException>(() => avatars.EnvoyerPhotoAsync(employe.Id, "<svg/>"u8.ToArray(), Ct));
        Assert.True(refus.EstRefusMetier);
        Assert.Contains("JPEG", refus.Probleme!.Detail);
        espion.ToutAEteAppele();
    }

    [Fact]
    public async Task Conseil()
    {
        await using var api = new UsineApi();
        var (employe, http) = await ConnecterAsync(api, "conseil.01", Role.Conseiller);
        var (conseil, espion) = Espion<IClientsApi>.Autour(new HttpClientsApi(http, api.Horloge));
        var moi = new Acteur(employe.Id, employe.Login);

        var demande = new DemandeClient(Guid.NewGuid(), TypeClient.Particulier, "Awa", "Dossou", new DateOnly(1990, 5, 17),
            PieceIdentite.Passeport, "AB123456", null, "+229 01 97 11 22 33", "awa@test.bj", "Cotonou", TypeCompte.Courant, "XOF");
        var cree = await conseil.CreerClientAsync(moi, demande, Ct);
        Assert.Equal(IssueCreationClient.Cree, cree.Issue);
        var client = cree.ClientId!.Value;
        Assert.False(string.IsNullOrEmpty(cree.Compte));

        var doublon = await conseil.CreerClientAsync(moi, demande with { Cle = Guid.NewGuid() }, Ct);
        Assert.Equal(IssueCreationClient.Doublon, doublon.Issue);
        Assert.Equal(client, doublon.Existant!.Id);
        var refus = await conseil.CreerClientAsync(moi, demande with { Cle = Guid.NewGuid(), Prenom = "" }, Ct);
        Assert.Equal(IssueCreationClient.Refuse, refus.Issue);
        Assert.Contains("prénom", refus.Refus);

        var portefeuille = await conseil.ListerPortefeuilleAsync(employe.Id, new RechercheClients(FiltreClients.Particuliers, "dossou", 1, 20), Ct);
        Assert.Equal((client, "Awa", TypeClient.Particulier), (portefeuille.Clients.Single().Id, portefeuille.Clients[0].Prenom, portefeuille.Clients[0].Type));
        Assert.Equal(1, portefeuille.Resume.Clients);
        Assert.Empty((await conseil.ListerPortefeuilleAsync(employe.Id, new RechercheClients(FiltreClients.Professionnels, null, 1, 20), Ct)).Clients);

        var ouverture = await conseil.OuvrirCompteAsync(moi, new DemandeOuverture(Guid.NewGuid(), client, TypeCompte.Epargne, "Épargne d'Awa",
            "XOF", 50_000m, OrigineDepot.Especes, null, null, Motif), Ct);
        Assert.Equal(IssueOuverture.Ouvert, ouverture.Issue);

        var fiche = await conseil.LireFicheAsync(moi, client, Ct);
        Assert.Equal(2, fiche!.Comptes.Count);
        Assert.Equal("awa@test.bj", fiche.Coordonnees.Email);
        Assert.NotEmpty(fiche.Journal);
        Assert.Null(await conseil.LireFicheAsync(moi, Guid.NewGuid(), Ct));

        Assert.Equal(ResultatAcces.Fait, await conseil.ModifierCoordonneesAsync(moi, client, fiche.Coordonnees with { Adresse = "Porto-Novo" }, Motif, Ct));
        Assert.Equal(ResultatAcces.SansEffet, await conseil.ModifierCoordonneesAsync(moi, client, fiche.Coordonnees with { Adresse = "Porto-Novo" }, Motif, Ct));

        var comptes = await conseil.ListerComptesAsync(employe.Id, new RechercheComptes(TypeCompte.Epargne, StatutCompte.Actif, "dossou", 1, 20), Ct);
        var epargne = comptes.Comptes.Single();
        Assert.Equal((ouverture.Numero, TypeCompte.Epargne), (epargne.Numero, epargne.Type));
        Assert.Equal(ResultatAcces.Fait, await conseil.ChangerBlocageCompteAsync(moi, epargne.Id, DecisionCompte.Bloquer, Motif, Ct));
        Assert.Equal(StatutCompte.Bloque, (await conseil.LireCompteAsync(moi, epargne.Numero, Ct))!.Compte.Statut);
        Assert.Equal(ResultatAcces.Fait, await conseil.ChangerBlocageCompteAsync(moi, epargne.Id, DecisionCompte.Debloquer, Motif, Ct));
        Assert.Null(await conseil.LireCompteAsync(moi, "INCONNU", Ct));

        Assert.Equal(IssueDemandeAcces.Creee, await conseil.CreerDemandeAccesAsync(moi, client, Ct));
        Assert.Equal(IssueDemandeAcces.DemandeEnCours, await conseil.CreerDemandeAccesAsync(moi, client, Ct));
        Assert.Equal(1, await conseil.DemandesAccesEnAttenteAsync(employe.Id, Ct));
        var acces = await conseil.ListerAccesAsync(employe.Id, new RechercheAcces(FiltreAcces.Actifs, null, 1, 20), Ct);
        Assert.Equal(ResultatAcces.Fait, await conseil.TraiterDemandeAccesAsync(moi, acces.Demandes.Single().Id, DecisionDemande.Activer, Motif, Ct));
        Assert.Equal(IssueDemandeAcces.AccesExistant, await conseil.CreerDemandeAccesAsync(moi, client, Ct));
        Assert.Equal(ResultatAcces.Fait, await conseil.EnvoyerNouveauCodeAsync(moi, client, Ct));
        Assert.Equal(ResultatAcces.Fait, await conseil.ChangerAccesEnLigneAsync(moi, client, DecisionAcces.Geler, Motif, Ct));
        Assert.Equal(AccesEnLigne.Gele, (await conseil.LireFicheAsync(moi, client, Ct))!.Acces.Etat);
        Assert.Equal(ResultatAcces.Fait, await conseil.ChangerAccesEnLigneAsync(moi, client, DecisionAcces.Reactiver, Motif, Ct));

        var (tableau, espionTableau) = Espion<ITableauDeBordApi>.Autour(new HttpTableauDeBordApi(http));
        foreach (var periode in Enum.GetValues<PeriodeTableau>())
            foreach (var echelle in Enum.GetValues<EchelleEncours>())
            {
                var t = await tableau.LireAsync(employe.Id, periode, echelle, Ct);
                Assert.Equal(1, t.Clients);
                Assert.NotEmpty(t.SerieEncours);
                Assert.All(t.SerieEncours, p => Assert.NotEqual(default, p.Date));
            }

        // Virement vers le client d'un autre conseiller, désigné par son numéro de compte et son nom.
        await api.BaseAsync(async db => { db.Comptes.Single(c => c.Id == epargne.Id).Crediter(20_000m); return await db.SaveChangesAsync(); });
        var ailleurs = await api.AjouterCompteAsync("Koffi", "Adjovi", 0m);
        var virement = new DemandeVirement(Guid.NewGuid(), epargne.Id, epargne.Numero, ailleurs.NumeroCompte, "Koffi Adjovi", 15_000m, "Loyer de janvier");
        var fait = await conseil.VirerAsync(moi, virement, Ct);
        Assert.Equal((IssueVirement.Enregistre, false), (fait.Issue, string.IsNullOrEmpty(fait.Reference)));
        Assert.Equal(fait, await conseil.VirerAsync(moi, virement, Ct));
        var refuse = await conseil.VirerAsync(moi, virement with { Cle = Guid.NewGuid(), Beneficiaire = "Awa Dossou" }, Ct);
        Assert.Equal(IssueVirement.Refuse, refuse.Issue);
        Assert.Contains("ce numéro et à ce nom", refuse.Refus);
        Assert.Equal(IssueVirement.Introuvable, (await conseil.VirerAsync(moi, virement with { Cle = Guid.NewGuid(), CompteSourceId = ailleurs.Id }, Ct)).Issue);

        espion.ToutAEteAppele();
        espionTableau.ToutAEteAppele();
    }

    /// <summary>Demande faite sur le site, telle que CoreSync l'enregistre.</summary>
    internal static StarBank.Domain.Entities.DemandeOuverture Ouverture(UsineApi api, string reference) => new()
    {
        Id = Guid.NewGuid(), Reference = reference, Pays = "bj", Civilite = StarBank.Domain.Enums.Civilite.Madame, Prenom = "Awa", Nom = "Dossou",
        DateNaissance = new DateOnly(1990, 5, 17), Email = "awa@test.bj", Telephone = "2290197112233", Ville = "Cotonou",
        VersionAccords = "2026-12", RecueLe = api.Horloge.GetUtcNow().UtcDateTime
    };

    [Fact]
    public async Task Demandes_d_ouverture()
    {
        await using var api = new UsineApi();
        var (employe, http) = await ConnecterAsync(api, "conseil.01", Role.Conseiller);
        var (ouvertures, espion) = Espion<IOuverturesApi>.Autour(new HttpOuverturesApi(http, api.Horloge));
        var (aCreer, aRefuser) = (Ouverture(api, "DEM-CREER"), Ouverture(api, "DEM-REFUSER"));
        await api.BaseAsync(async db => { db.DemandesOuverture.AddRange(aCreer, aRefuser); return await db.SaveChangesAsync(); });

        Assert.Equal(2, await ouvertures.CompterAsync(Ct));
        var liste = await ouvertures.ListerAsync(Ct);
        Assert.Equal((2, 2), (liste.Total, liste.Demandes.Count));
        var lue = await ouvertures.LireAsync(aCreer.Id, Ct);
        Assert.Equal(new Ouverture(aCreer.Id, "DEM-CREER", StarBank.BackOffice.Conseil.ApiCore.Civilite.Madame, "Awa", "Dossou", new DateOnly(1990, 5, 17),
            "awa@test.bj", "2290197112233", "Cotonou", new DateTimeOffset(aCreer.RecueLe, TimeSpan.Zero)), lue);
        Assert.Null(await ouvertures.LireAsync(Guid.NewGuid(), Ct));

        Assert.Equal(ResultatAcces.Fait, await ouvertures.RefuserAsync(aRefuser.Id, Motif, Ct));
        Assert.Equal(ResultatAcces.SansEffet, await ouvertures.RefuserAsync(aRefuser.Id, Motif, Ct));
        Assert.Equal(ResultatAcces.Introuvable, await ouvertures.RefuserAsync(Guid.NewGuid(), Motif, Ct));

        // Créer le client accepte la demande et ouvre son accès en ligne.
        var conseil = new HttpClientsApi(http, api.Horloge);
        var moi = new Acteur(employe.Id, employe.Login);
        var demande = new DemandeClient(Guid.NewGuid(), TypeClient.Particulier, "Awa", "Dossou", new DateOnly(1990, 5, 17), PieceIdentite.Passeport,
            "AB123456", null, "+229 01 97 11 22 33", "awa@test.bj", "Cotonou", TypeCompte.Courant, "XOF",
            StarBank.BackOffice.Conseil.ApiCore.Civilite.Madame, aCreer.Id);
        var cree = await conseil.CreerClientAsync(moi, demande, Ct);
        Assert.Equal(IssueCreationClient.Cree, cree.Issue);
        Assert.Equal(AccesEnLigne.Actif, (await conseil.LireFicheAsync(moi, cree.ClientId!.Value, Ct))!.Acces.Etat);
        Assert.Equal(0, await ouvertures.CompterAsync(Ct));

        var tropTard = await conseil.CreerClientAsync(moi, demande with { Cle = Guid.NewGuid(), Telephone = "+229 01 97 11 22 44", NumeroPiece = "ZZ999999" }, Ct);
        Assert.Equal(IssueCreationClient.Refuse, tropTard.Issue);
        Assert.Contains("déjà", tropTard.Refus);
        espion.ToutAEteAppele();
    }

    [Fact]
    public async Task Guichet_puis_comptabilite()
    {
        await using var api = new UsineApi();
        var compte = await api.AjouterCompteAsync("Koffi", "Adjovi", 5_000_000m);
        var (employeGuichet, httpGuichet) = await ConnecterAsync(api, "guichet.01", Role.Guichetier);
        var (employeCompta, httpCompta) = await ConnecterAsync(api, "compta.01", Role.Comptable);
        var (guichet, espionGuichet) = Espion<IGuichetApi>.Autour(new HttpGuichetApi(httpGuichet, api.Horloge));
        var (compta, espionCompta) = Espion<ITransactionsEnAttenteApi>.Autour(new HttpTransactionsEnAttenteApi(httpCompta, api.Horloge));
        var guichetier = new Guichetier(employeGuichet.Id, employeGuichet.Login);
        var comptable = new Validateur(employeCompta.Id, employeCompta.Login);
        DemandeOperation Depot(decimal montant) => new(Guid.NewGuid(), compte.NumeroCompte, SensGuichet.Depot, montant, Motif, null);

        Assert.Equal(StatutCaisse.NonOuverte, (await guichet.LireCaisseAsync(guichetier, Ct)).Statut);
        Assert.Equal(IssueOperation.CaisseFermee, (await guichet.EnregistrerAsync(guichetier, Depot(10_000m), Ct)).Issue);
        Assert.Equal(StatutCaisse.Ouverte, (await guichet.OuvrirCaisseAsync(guichetier, 1_000_000m, Ct)).Caisse!.Statut);
        Assert.True((await guichet.OuvrirCaisseAsync(guichetier, 1_000_000m, Ct)).Refusee);

        Assert.Equal(compte.NumeroCompte, (await guichet.RechercherComptesAsync(guichetier, "adjovi", Ct)).Single().Numero);
        Assert.Equal(5_000_000m, (await guichet.LireCompteAsync(guichetier, compte.NumeroCompte, Ct))!.Solde);
        Assert.Null(await guichet.LireCompteAsync(guichetier, "INCONNU", Ct));

        Assert.Equal(IssueOperation.Executee, (await guichet.EnregistrerAsync(guichetier, Depot(10_000m), Ct)).Issue);
        var retrait = await guichet.EnregistrerAsync(guichetier,
            Depot(20_000m) with { Sens = SensGuichet.Retrait, Piece = new PiecePresentee(TypePiece.Passeport, "ZZ999999") }, Ct);
        Assert.Equal(IssueOperation.Refusee, retrait.Issue); // aucune pièce enregistrée pour ce client
        Assert.False(string.IsNullOrEmpty(retrait.Refus));
        // Au-delà du seuil : la comptabilité décide.
        Assert.Equal(IssueOperation.EnAttente, (await guichet.EnregistrerAsync(guichetier, Depot(2_000_000m), Ct)).Issue);
        Assert.Equal(IssueOperation.EnAttente, (await guichet.EnregistrerAsync(guichetier, Depot(3_000_000m), Ct)).Issue);

        var attente = await compta.ListerAsync(comptable, Ct);
        Assert.Equal([2_000_000m, 3_000_000m], attente.Select(t => t.Montant).Order());
        var validee = attente.Single(t => t.Montant == 2_000_000m).Id;
        Assert.Equal(IssueDecision.Faite, await compta.DeciderAsync(comptable, validee, DecisionTransaction.Valider, Motif, Ct));
        Assert.Equal(IssueDecision.DejaTraitee, await compta.DeciderAsync(comptable, validee, DecisionTransaction.Valider, Motif, Ct));
        Assert.Equal(IssueDecision.Faite, await compta.DeciderAsync(comptable, attente.Single(t => t.Montant == 3_000_000m).Id, DecisionTransaction.Rejeter, Motif, Ct));
        Assert.Equal(IssueDecision.Introuvable, await compta.DeciderAsync(comptable, Guid.NewGuid(), DecisionTransaction.Valider, Motif, Ct));

        // Quatre yeux : le comptable ne valide pas ce qu'il a saisi lui-même.
        var sienne = await api.AjouterTransactionAsync(compte, employeCompta);
        Assert.Equal(IssueDecision.QuatreYeux, await compta.DeciderAsync(comptable, sienne.Id, DecisionTransaction.Valider, Motif, Ct));

        var historique = await compta.ListerHistoriqueAsync(comptable, new RechercheHistorique(PeriodeHistorique.SeptJours, FiltreDecisions.Validees, "adjovi", 1, 20), Ct);
        Assert.Equal(validee, historique.Decisions.Single().Id);
        Assert.Equal(DecisionTransaction.Valider, (await compta.LireDecisionAsync(comptable, validee, Ct))!.Decision);
        Assert.Null(await compta.LireDecisionAsync(comptable, Guid.NewGuid(), Ct));
        var jour = DateOnly.FromDateTime(BackOffice.Commun.Formatage.Format.EnAgence(api.Horloge.GetUtcNow()).DateTime);
        var etat = await compta.LireEtatDuJourAsync(comptable, jour, Ct);
        Assert.Equal((2, 1, 10_000m), (etat.Decisions.Count, etat.Especes!.Depots, etat.Especes.MontantDepots));

        var cloture = await guichet.CloturerCaisseAsync(guichetier, 3_010_000m, Ct);
        Assert.Equal((StatutCaisse.Cloturee, 3_010_000m), (cloture.Caisse!.Statut, cloture.Caisse.EspecesAttenduesCloture));
        Assert.Contains(cloture.Caisse.Operations, o => o.Statut == StatutOperationGuichet.Rejetee);

        // Caisse d'un jour passé restée ouverte : signalée, puis clôturée avec un motif.
        var veille = jour.AddDays(-1);
        await api.BaseAsync(async db =>
        {
            db.Caisses.Add(new StarBank.Domain.Entities.Caisse { GuichetierId = employeGuichet.Id, Jour = veille, FondsOuverture = 500_000m, OuverteLe = api.Horloge.GetUtcNow().UtcDateTime.AddDays(-1) });
            return await db.SaveChangesAsync();
        });
        Assert.Equal(veille, (await guichet.LireCaisseAsync(guichetier, Ct)).AncienneOuverte);
        Assert.Equal((veille, 500_000m), ((await guichet.LireAncienneCaisseAsync(guichetier, veille, Ct)).Jour, (await guichet.LireAncienneCaisseAsync(guichetier, veille, Ct)).FondsOuverture));
        Assert.Equal(StatutCaisse.Cloturee, (await guichet.CloturerAncienneCaisseAsync(guichetier, veille, 500_000m, Motif, Ct)).Caisse!.Statut);
        Assert.Null((await guichet.LireCaisseAsync(guichetier, Ct)).AncienneOuverte);

        var (_, httpAdmin) = await ConnecterAsync(api, "admin.audit", Role.Administrateur);
        var audit = await new HttpAdministrationApi(httpAdmin, api.Horloge).RechercherAuditAsync(
            new RechercheAudit(PeriodeAudit.Aujourdhui, FiltreAudit.Tous, "cloturer", 1, 20), Ct);
        Assert.Contains(audit.Entrees, e => e.Motif == Motif);
        Assert.Contains(audit.Entrees, e => e.Motif is null);

        espionGuichet.ToutAEteAppele();
        espionCompta.ToutAEteAppele();
    }

    [Fact]
    public async Task Controle_interne()
    {
        await using var api = new UsineApi();
        var compte = await api.AjouterCompteAsync("Koffi", "Adjovi", 5_000m); // solde sans aucune opération : faux
        var guichetier = await api.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var (employe, http) = await ConnecterAsync(api, "compta.01", Role.Comptable);
        var hier = api.Horloge.GetUtcNow().UtcDateTime.AddDays(-1);
        var caisse = new Caisse { GuichetierId = guichetier.Id, Jour = DateOnly.FromDateTime(hier), FondsOuverture = 5_000m, OuverteLe = hier };
        caisse.Cloturer(4_000m, 5_000m, hier);
        await api.BaseAsync(async db => { db.Caisses.Add(caisse); return await db.SaveChangesAsync(); });
        var (controle, espion) = Espion<IControleApi>.Autour(new HttpControleApi(http));
        var moi = new Validateur(employe.Id, employe.Login);

        Assert.Equal(1, await controle.CompterAsync(Ct));
        var lu = await controle.LireAsync(Ct);
        Assert.Equal((compte.NumeroCompte, 5_000m, 0m), lu.SoldesFaux.Select(s => (s.NumeroCompte, s.Solde, s.SoldeCalcule)).Single());
        Assert.Null(lu.DernierControle);
        Assert.Equal((EtatCaisseControlee.AExpliquer, -1_000m), lu.Caisses.Select(c => (c.Etat, c.Ecart!.Value)).Single());

        Assert.Null(await controle.ExpliquerAsync(moi, caisse.Id, Motif, Ct));
        Assert.Contains("écart", await controle.ExpliquerAsync(moi, caisse.Id, Motif, Ct));
        Assert.Equal(("compta.01", Motif), (await controle.LireAsync(Ct)).Caisses.Select(c => (c.ExpliquePar, c.Motif)).Single());

        var oubliee = new Caisse { GuichetierId = guichetier.Id, Jour = DateOnly.FromDateTime(hier).AddDays(-1), FondsOuverture = 5_000m, OuverteLe = hier.AddDays(-1) };
        await api.BaseAsync(async db => { db.Caisses.Add(oubliee); return await db.SaveChangesAsync(); });
        Assert.Null(await controle.CloturerAsync(moi, oubliee.Id, 4_500m, Motif, Ct));
        Assert.Contains("déjà clôturée", await controle.CloturerAsync(moi, oubliee.Id, 4_500m, Motif, Ct));
        Assert.Equal(("compta.01", -500m), (await controle.LireAsync(Ct)).Caisses.Where(c => c.Id == oubliee.Id).Select(c => (c.ClotureePar, c.Ecart!.Value)).Single());
        espion.ToutAEteAppele();
    }

    [Fact]
    public async Task Portefeuilles_des_conseillers()
    {
        await using var api = new UsineApi();
        await api.AjouterCompteAsync("Koffi", "Adjovi", 5_000m); // client sans conseiller
        var conseiller = await api.AjouterEmployeAsync("conseil.01", Role.Conseiller);
        var autre = await api.AjouterEmployeAsync("conseil.02", Role.Conseiller);
        var (_, http) = await ConnecterAsync(api, "admin.01", Role.Administrateur);
        var (portefeuilles, espion) = Espion<IPortefeuillesApi>.Autour(new HttpPortefeuillesApi(http));

        Assert.Equal((1, 2), ((await portefeuilles.LireAsync(Ct)) is var r ? (r.SansConseiller, r.Portefeuilles.Count) : default));
        Assert.Equal(new ResultatTransfert(1), await portefeuilles.TransfererAsync(null, conseiller.Id, Motif, Ct));
        Assert.Equal(new ResultatTransfert(1), await portefeuilles.TransfererAsync(conseiller.Id, autre.Id, Motif, Ct));
        Assert.Contains("vide", (await portefeuilles.TransfererAsync(conseiller.Id, autre.Id, Motif, Ct)).Refus);
        var recu = (await portefeuilles.LireAsync(Ct)).Portefeuilles.Single(p => p.Clients == 1);
        Assert.Equal((autre.Id, true), (recu.EmployeId, recu.ConseillerActif));
        espion.ToutAEteAppele();
    }

    [Fact]
    public async Task Ressources_humaines()
    {
        await using var api = new UsineApi();
        var (employe, http) = await ConnecterAsync(api, "rh.01", Role.RH);
        var (rh, espion) = Espion<IEmployesApi>.Autour(new HttpEmployesApi(http));
        var moi = new AuteurRH(employe.Id, employe.Login, false);
        var demande = new DemandeEmploye(Guid.NewGuid(), "EMP-900", "Sèna Adjovi", "sena.adjovi", "Guichetier", "Provisoire-2026-abcd");

        var cree = await rh.CreerAsync(moi, demande, Ct);
        Assert.Equal(IssueCreationEmploye.Cree, cree.Issue);
        Assert.Equal((IssueCreationEmploye.DejaCree, cree.Id), ((await rh.CreerAsync(moi, demande, Ct)) is var d ? (d.Issue, d.Id) : default));
        Assert.Equal((IssueCreationEmploye.Doublon, "Login"),
            (await rh.CreerAsync(moi, demande with { Cle = Guid.NewGuid(), Matricule = "EMP-901" }, Ct)) is var e ? (e.Issue, e.Champ) : default);

        Assert.Contains(await rh.ListerAsync(Ct), x => x.Login == "sena.adjovi" && x.Role == "Guichetier" && x.DoitChangerMotDePasse);
        var id = cree.Id!.Value;
        Assert.Equal(IssueChangementEmploye.Fait, (await rh.ChangerEtatAsync(moi, id, DecisionEmploye.Desactiver, Motif, Ct)).Issue);
        Assert.Equal(IssueChangementEmploye.Fait, (await rh.ChangerEtatAsync(moi, id, DecisionEmploye.Reactiver, Motif, Ct)).Issue);
        Assert.Equal(IssueChangementEmploye.Fait, (await rh.ChangerRoleAsync(moi, id, "Conseiller", Motif, Ct)).Issue);
        Assert.Equal("Conseiller", (await rh.LireAsync(id, Ct))!.Employe.Role);
        Assert.Equal(IssueChangementEmploye.Refuse, (await rh.ChangerRoleAsync(moi, id, "Comptable", Motif, Ct)).Issue);
        // Réservé à l'administrateur : le message de l'API arrive jusqu'à l'écran.
        var reserve = await rh.ReinitialiserSecondFacteurAsync(moi, id, Motif, Ct);
        Assert.Equal(IssueChangementEmploye.Refuse, reserve.Issue);
        Assert.Contains("administrateur", reserve.Refus);
        var (admin, httpAdmin) = await ConnecterAsync(api, "admin.01", Role.Administrateur);
        var parAdmin = new HttpEmployesApi(httpAdmin);
        var lui = new AuteurRH(admin.Id, admin.Login, true);
        Assert.Equal(IssueChangementEmploye.Fait, (await parAdmin.ReinitialiserSecondFacteurAsync(lui, id, Motif, Ct)).Issue);
        Assert.Equal(IssueChangementEmploye.Fait, (await parAdmin.ReinitialiserMotDePasseAsync(lui, id, "Autre-provisoire-2026", Motif, Ct)).Issue);
        Assert.NotNull(await rh.ReinitialiserMotDePasseAsync(moi, id, "Autre-provisoire-2027", Motif, Ct));
        Assert.Equal(IssueChangementEmploye.Refuse, (await rh.ChangerEtatAsync(moi, employe.Id, DecisionEmploye.Desactiver, Motif, Ct)).Issue);
        Assert.Equal(IssueChangementEmploye.Introuvable, (await rh.ChangerEtatAsync(moi, Guid.NewGuid(), DecisionEmploye.Desactiver, Motif, Ct)).Issue);
        Assert.Null(await rh.LireAsync(Guid.NewGuid(), Ct));

        // Compte jamais utilisé : la RH enregistre l'adresse et envoie un lien sans administrateur.
        Assert.Contains("e-mail", (await rh.EnvoyerLienAsync(moi, id, Motif, Ct)).Refus);
        Assert.Equal(IssueChangementEmploye.Fait, (await rh.ModifierCourrielAsync(moi, id, "sena@test.bj", Motif, Ct)).Issue);
        Assert.Equal(IssueChangementEmploye.Refuse, (await rh.ModifierCourrielAsync(moi, id, "sena@test.bj", Motif, Ct)).Issue);
        Assert.Equal(IssueChangementEmploye.Fait, (await rh.EnvoyerLienAsync(moi, id, Motif, Ct)).Issue);
        Assert.Equal("sena@test.bj", (await rh.LireAsync(id, Ct))!.Employe.Email);
        var parLien = new DemandeEmploye(Guid.NewGuid(), "EMP-902", "Aïcha Dossou", "aicha.dossou", "Guichetier", null, "aicha@test.bj");
        Assert.Equal(IssueCreationEmploye.Cree, (await rh.CreerAsync(moi, parLien, Ct)).Issue);

        var fiche = await rh.LireAsync(id, Ct);
        Assert.Contains(fiche!.Journal, j => j.Action == "Envoi d'un lien de mot de passe" && j.Motif == Motif);
        Assert.Contains(fiche.Journal, j => j.Action.StartsWith("Désactivation du compte") && j.Motif == Motif);
        espion.ToutAEteAppele();
    }

    [Fact]
    public async Task Administration()
    {
        await using var api = new UsineApi();
        var (guichetier, httpGuichet) = await ConnecterAsync(api, "guichet.01", Role.Guichetier);
        await api.AjouterEmployeAsync("rh.01", Role.RH);
        await api.ConnexionCompleteAsync("rh.01");
        var (_, http) = await ConnecterAsync(api, "admin.01", Role.Administrateur);
        var (admin, espion) = Espion<IAdministrationApi>.Autour(new HttpAdministrationApi(http, api.Horloge));
        await new HttpAuthApi(api.CreateClient()).ConnexionAsync("inconnu", "mauvais-mot-de-passe", Ct);
        await httpGuichet.GetAsync("api/admin/statistiques"); // 403, visible au journal

        var stats = await admin.LireStatistiquesAsync(Ct);
        Assert.Equal((3, 3), (stats.EmployesTotal, stats.SessionsOuvertes));
        Assert.Contains(stats.ParRole, r => r is { Role: "Guichetier", Total: 1 });
        Assert.True(stats.Securite.AccesInterdits >= 1);

        var echecs = await admin.ListerEchecsConnexionAsync(api.Horloge.GetUtcNow().AddHours(-24), Ct);
        Assert.Contains(echecs.ParLogin, l => l is { Login: "inconnu", LoginExistant: false });

        var connexions = await admin.LireConnexionsAsync(Ct);
        Assert.Equal(7, connexions.Jours.Count);
        Assert.Equal((3, 1), (connexions.Jours[^1].Reussies, connexions.Jours[^1].Refusees));
        Assert.Contains(connexions.ComptesVises, c => c is { Login: "inconnu", LoginExistant: false, Echecs: 1 });

        var sessions = await admin.ListerSessionsAsync(Ct);
        var courante = sessions.Single(s => s.Courante);
        Assert.Equal(IssueFermetureSession.SessionCourante, await admin.FermerSessionAsync(courante.Id, Ct));
        var rh = sessions.Single(s => s.Login == "rh.01");
        Assert.Equal(IssueFermetureSession.Fermee, await admin.FermerSessionAsync(rh.Id, Ct));
        Assert.Equal(IssueFermetureSession.DejaFermee, await admin.FermerSessionAsync(rh.Id, Ct));
        Assert.Equal(IssueFermetureSession.Introuvable, await admin.FermerSessionAsync(Guid.NewGuid(), Ct));
        Assert.Equal(IssueRevocationSessions.Faite, await admin.RevoquerSessionsAsync(guichetier.Id, Ct));
        Assert.Equal(IssueRevocationSessions.Introuvable, await admin.RevoquerSessionsAsync(Guid.NewGuid(), Ct));

        var tout = new RechercheAudit(PeriodeAudit.SeptJours, FiltreAudit.Tous, null, 1, 50);
        var journal = await admin.RechercherAuditAsync(tout, Ct);
        Assert.NotEmpty(journal.Entrees);
        var refuses = await admin.RechercherAuditAsync(tout with { Filtre = FiltreAudit.Refuses }, Ct);
        Assert.InRange(refuses.Total, 1, journal.Total - 1); // le filtre est bien compris par l'API
        Assert.All(refuses.Entrees, e => Assert.StartsWith("4", e.Resultat));
        var sensibles = await admin.RechercherAuditAsync(tout with { Filtre = FiltreAudit.Sensibles }, Ct);
        Assert.NotEmpty(sensibles.Entrees);
        Assert.All(sensibles.Entrees, e => Assert.True(e.Sensible));

        var export = await admin.ExporterAuditAsync(tout with { Filtre = FiltreAudit.Refuses }, Ct);
        Assert.StartsWith("audit-", export.NomFichier);
        Assert.Equal(IssueVerificationExport.Integre, (await admin.VerifierExportAsync(export.Contenu, Ct)).Issue);

        Assert.NotEmpty(await admin.LireParametresAsync(Ct));
        espion.ToutAEteAppele();
    }
}

internal static class OutilsClients
{
    /// <summary>Client tel que le back-office l'utilise : aucun en-tête Accept ajouté, XmlApiClient pose le sien.</summary>
    public static HttpClient CreateClientAvecJeton(this UsineApi api, string jeton)
    {
        var http = api.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", jeton);
        return http;
    }
}
