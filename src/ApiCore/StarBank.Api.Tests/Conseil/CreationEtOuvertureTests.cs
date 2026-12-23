using System.Net;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Guichet;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Common;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Conseil;

/// <summary>Création de client, ouverture de compte (dépôt attendu ou virement) et modification des coordonnées.</summary>
public class CreationEtOuvertureTests
{
    private static (HttpStatusCode, string?) Reduit((HttpStatusCode Statut, string? Code, string? Detail) r) => (r.Statut, r.Code);

    private static string NouveauClient(
        string nom = "Dossou", string? prenom = "Élodie", string type = "Particulier", string? piece = "AB123456",
        string? rccm = null, string telephone = "+229 01 97 45 45 12", string email = "elodie@test.bj", string compte = "Courant",
        string? supplement = null, string dateNaissance = "1990-05-17") =>
        $"<NouveauClient><Nom>{nom}</Nom>{(prenom is null ? "" : $"<Prenom>{prenom}</Prenom>")}<Type>{type}</Type>"
        + $"<Telephone>{telephone}</Telephone><Email>{email}</Email><Adresse>Cotonou, Fidjrossè</Adresse><DateNaissance>{dateNaissance}</DateNaissance>"
        + (piece is null ? "" : $"<TypePiece>Passeport</TypePiece><NumeroPiece>{piece}</NumeroPiece>")
        + (rccm is null ? "" : $"<Rccm>{rccm}</Rccm>")
        + $"<TypeComptePrincipal>{compte}</TypeComptePrincipal><Devise>XOF</Devise>{supplement}</NouveauClient>";

    // ---------- Création de client ----------

    [Fact]
    public async Task La_creation_enregistre_adresse_naissance_piece_et_compte_principal_dans_le_portefeuille_du_conseiller()
    {
        await using var c = await ContexteConseil.CreerAsync();

        var reponse = await ContexteConseil.PostAvecCleAsync(c.ConseilA, "api/clients", NouveauClient(), Guid.NewGuid());
        var xml = await ContexteConseil.XmlAsync(reponse, HttpStatusCode.Created);

        Assert.StartsWith("CLI", xml.Element("NumeroClient")!.Value);
        Assert.Equal("3456", xml.Element("PieceFin")!.Value);
        Assert.Single(xml.Element("Comptes")!.Elements());
        var client = await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync());
        Assert.Equal(c.A.Id, client.ConseillerId);
        Assert.Equal("Cotonou, Fidjrossè", client.Adresse);
        Assert.Equal(new DateOnly(1990, 5, 17), client.DateNaissance);
        Assert.Equal("2290197454512", client.TelephoneChiffres);
        Assert.NotNull(client.IdentiteVerifieeLe);
        Assert.DoesNotContain("AB123456", client.PieceEmpreinte);
        var audit = await c.JournalAsync();
        Assert.Equal(client.Id, audit.Single(l => l.Action == "POST api/clients").ClientId);
        Assert.DoesNotContain(audit, l => (l.Ressource + l.Motif + l.Recherche).Contains("AB123456"));
    }

    [Fact]
    public async Task Rejouer_la_meme_cle_renvoie_le_meme_client_et_une_autre_demande_avec_cette_cle_est_refusee()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var cle = Guid.NewGuid();

        var premiere = await ContexteConseil.XmlAsync(await ContexteConseil.PostAvecCleAsync(c.ConseilA, "api/clients", NouveauClient(), cle), HttpStatusCode.Created);
        var rejeu = await ContexteConseil.XmlAsync(await ContexteConseil.PostAvecCleAsync(c.ConseilA, "api/clients", NouveauClient(), cle));
        var autre = await OutilsGuichet.RefusAsync(await ContexteConseil.PostAvecCleAsync(c.ConseilA, "api/clients", NouveauClient(nom: "Zinsou"), cle));
        var autreConseiller = await OutilsGuichet.RefusAsync(await ContexteConseil.PostAvecCleAsync(c.ConseilB, "api/clients", NouveauClient(), cle));

        Assert.Equal(premiere.Element("Id")!.Value, rejeu.Element("Id")!.Value);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "CleUtilisee"), Reduit(autre));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "CleUtilisee"), Reduit(autreConseiller));
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.Clients.CountAsync()));
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.Comptes.CountAsync()));
    }

    [Fact]
    public async Task Les_regles_de_creation_exigent_piece_rccm_et_un_compte_principal_coherent()
    {
        await using var c = await ContexteConseil.CreerAsync();
        async Task<(HttpStatusCode, string?)> EnvoyerAsync(string corps) =>
            Reduit(await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync("api/clients", UsineApi.Xml(corps))));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "PieceRequise"), await EnvoyerAsync(NouveauClient(piece: null)));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "RccmRequis"), await EnvoyerAsync(NouveauClient(nom: "Atlantique", prenom: null, type: "Professionnel", compte: "Professionnel", piece: null)));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ComptePrincipalIncoherent"), await EnvoyerAsync(NouveauClient(compte: "Professionnel")));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ComptePrincipalIncoherent"), await EnvoyerAsync(NouveauClient(nom: "Atlantique", prenom: null, type: "Professionnel", rccm: "RB/COT/21 B 1", compte: "Courant", piece: null)));
        Assert.Equal(0, await c.Usine.BaseAsync(db => db.Clients.CountAsync()));
    }

    [Fact]
    public async Task Un_professionnel_n_a_pas_besoin_de_prenom_ni_de_piece_mais_d_un_rccm()
    {
        await using var c = await ContexteConseil.CreerAsync();

        var reponse = await c.ConseilA.PostAsync("api/clients", UsineApi.Xml(NouveauClient(
            nom: "Atlantique SARL", prenom: null, type: "Professionnel", piece: null, rccm: "RB/COT/21 B 1234", compte: "Professionnel")));

        var xml = await ContexteConseil.XmlAsync(reponse, HttpStatusCode.Created);
        Assert.Equal("Professionnel", xml.Element("Type")!.Value);
        var client = await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().Include(x => x.Comptes).SingleAsync());
        Assert.Equal("", client.Prenom);
        Assert.Equal("RB/COT/21 B 1234", client.Rccm);
        Assert.Equal(TypeCompte.Professionnel, client.Comptes.Single().Type);
        Assert.Null(client.IdentiteVerifieeLe);
        Assert.Equal("atlantique sarl", client.NomRecherche);
    }

    [Theory]
    [InlineData(null, "1990-05-17")]
    [InlineData("Élodie", "17/05/1990")]
    [InlineData("Élodie", "2999-01-01")]
    public async Task Une_saisie_invalide_est_refusee_en_400(string? prenom, string naissance)
    {
        await using var c = await ContexteConseil.CreerAsync();

        var reponse = await c.ConseilA.PostAsync("api/clients", UsineApi.Xml(NouveauClient(prenom: prenom, dateNaissance: naissance)));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
        Assert.Equal(0, await c.Usine.BaseAsync(db => db.Clients.CountAsync()));
    }

    [Fact]
    public async Task Les_doublons_de_telephone_d_email_et_de_piece_sont_refuses_en_409_avec_le_client_existant()
    {
        await using var c = await ContexteConseil.CreerAsync();
        await ContexteConseil.XmlAsync(await c.ConseilA.PostAsync("api/clients", UsineApi.Xml(NouveauClient())), HttpStatusCode.Created);
        var existant = await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync());

        async Task<XElement> DoublonAsync(string corps, HttpClient? http = null)
        {
            var r = await (http ?? c.ConseilA).PostAsync("api/clients", UsineApi.Xml(corps));
            Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
            return await UsineApi.LireXmlAsync(r);
        }

        var parTelephone = await DoublonAsync(NouveauClient(nom: "Autre", piece: "ZZ999999", email: "autre@test.bj", telephone: "+229-01-97-45-45-12"));
        Assert.Equal("Doublon", UsineApi.Valeur(parTelephone, "code"));
        Assert.Equal("téléphone", UsineApi.Valeur(parTelephone, "champ"));
        Assert.Equal(existant.Id.ToString(), UsineApi.Valeur(parTelephone, "existantId"));
        Assert.Equal(existant.NumeroClient, UsineApi.Valeur(parTelephone, "existantNumeroClient"));
        Assert.Equal("Dossou", UsineApi.Valeur(parTelephone, "existantNom"));
        Assert.Equal("Particulier", UsineApi.Valeur(parTelephone, "existantType"));
        Assert.Equal("1", UsineApi.Valeur(parTelephone, "existantNombreComptes"));

        var parEmail = await DoublonAsync(NouveauClient(nom: "Autre", piece: "ZZ999999", email: "ELODIE@test.bj", telephone: "+229 01 11 11 11 11"));
        Assert.Equal("e-mail", UsineApi.Valeur(parEmail, "champ"));
        var parPiece = await DoublonAsync(NouveauClient(nom: "Autre", piece: "ab-12 3456", email: "autre@test.bj", telephone: "+229 01 11 11 11 11"));
        Assert.Equal("pièce d'identité", UsineApi.Valeur(parPiece, "champ"));

        // Client d'un autre portefeuille : le champ seulement, rien du client existant (portefeuilles étanches).
        var horsPortefeuille = await DoublonAsync(NouveauClient(nom: "Autre", piece: "ZZ999999", email: "autre@test.bj"), c.ConseilB);
        Assert.Equal("Doublon", UsineApi.Valeur(horsPortefeuille, "code"));
        Assert.Equal("téléphone", UsineApi.Valeur(horsPortefeuille, "champ"));
        Assert.Null(UsineApi.Valeur(horsPortefeuille, "existantId"));
        Assert.Null(UsineApi.Valeur(horsPortefeuille, "existantNom"));
        Assert.Null(UsineApi.Valeur(horsPortefeuille, "existantEncours"));
        Assert.Equal(existant.Id.ToString(), UsineApi.Valeur(await DoublonAsync(NouveauClient(nom: "Autre", piece: "ZZ999999", email: "autre@test.bj"), c.AdminHttp), "existantId"));
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.Clients.CountAsync()));
    }

    [Fact]
    public async Task Un_conseiller_ne_cree_que_dans_son_portefeuille_l_administrateur_choisit()
    {
        await using var c = await ContexteConseil.CreerAsync();

        var autreConseiller = await c.ConseilA.PostAsync("api/clients", UsineApi.Xml(NouveauClient(supplement: $"<ConseillerId>{c.B.Id}</ConseillerId>")));
        var parAdmin = await c.AdminHttp.PostAsync("api/clients", UsineApi.Xml(NouveauClient(supplement: $"<ConseillerId>{c.B.Id}</ConseillerId>")));
        var guichetier = await c.Guichet.PostAsync("api/clients", UsineApi.Xml(NouveauClient(nom: "X", piece: "ZZ999999", email: "x@t.bj", telephone: "+229 01 22 22 22 22")));

        Assert.Equal(HttpStatusCode.Forbidden, autreConseiller.StatusCode);
        Assert.Equal(HttpStatusCode.Created, parAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, guichetier.StatusCode);
        Assert.Equal(c.B.Id, (await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync())).ConseillerId);
    }

    /// <summary>Le back-office n'envoie pas de ConseillerId : créé par un administrateur, le client reste sans conseiller attitré.</summary>
    [Fact]
    public async Task L_administrateur_cree_sans_conseiller_et_son_propre_identifiant_n_est_pas_un_conseiller()
    {
        await using var c = await ContexteConseil.CreerAsync();

        var sansConseiller = await c.AdminHttp.PostAsync("api/clients", UsineApi.Xml(NouveauClient()));
        var avecSonId = await OutilsGuichet.RefusAsync(await c.AdminHttp.PostAsync("api/clients",
            UsineApi.Xml(NouveauClient(nom: "X", piece: "ZZ999999", email: "x@t.bj", telephone: "+229 01 22 22 22 22", supplement: $"<ConseillerId>{c.Admin.Id}</ConseillerId>"))));

        Assert.Equal(HttpStatusCode.Created, sansConseiller.StatusCode);
        Assert.Null((await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync())).ConseillerId);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, avecSonId.Statut);
    }

    /// <summary>Les routes partagées api/clients et api/comptes sont limitées au portefeuille pour un conseiller (404), pas pour le guichet.</summary>
    [Fact]
    public async Task Les_routes_partagees_clients_et_comptes_sont_etanches_entre_conseillers()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 20_000m);
        var modification = UsineApi.Xml($"<ModificationClient><Nom>Dossou</Nom><Prenom>Élodie</Prenom><ConseillerId>{c.B.Id}</ConseillerId><Actif>true</Actif><Motif>Changement de conseiller demandé.</Motif></ModificationClient>");
        var piece = UsineApi.Xml("<PieceClient><Type>Passeport</Type><Numero>ZZ999999</Numero></PieceClient>");

        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilB.GetAsync($"api/clients/{client.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilB.GetAsync($"api/comptes/{compte.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilB.GetAsync($"api/comptes/{compte.Id}/transactions")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilB.PostAsync($"api/comptes/{compte.Id}/bloquer", ContexteConseil.Decision())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilB.PutAsync($"api/clients/{client.Id}", modification)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilB.PutAsync($"api/clients/{client.Id}/piece", piece)).StatusCode);
        Assert.DoesNotContain(client.Id.ToString(), await c.ConseilB.GetStringAsync("api/clients"));

        // Le conseiller du client ne le confie pas à un autre portefeuille ; le guichet et l'administrateur consultent toujours.
        Assert.Equal(HttpStatusCode.Forbidden, (await c.ConseilA.PutAsync($"api/clients/{client.Id}", modification)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.ConseilA.GetAsync($"api/comptes/{compte.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.Guichet.GetAsync($"api/comptes/{compte.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.Compta.GetAsync($"api/clients/{client.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.AdminHttp.PostAsync($"api/comptes/{compte.Id}/bloquer", ContexteConseil.Decision())).StatusCode);
        Assert.Equal(c.A.Id, (await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync())).ConseillerId);
    }

    // ---------- Ouverture de compte ----------

    private static string Ouverture(
        Guid clientId, string type = "Epargne", decimal depot = 50_000m, string origine = "Especes", string? source = null,
        string? justificatif = null, string motif = "Ouverture demandée par le client au guichet.", string intitule = "Épargne projet") =>
        $"<OuvertureCompte><ClientId>{clientId}</ClientId><Type>{type}</Type><Devise>XOF</Devise><Intitule>{intitule}</Intitule>"
        + $"<DepotInitial>{ContexteConseil.Nombre(depot)}</DepotInitial><Origine>{origine}</Origine>"
        + (source is null ? "" : $"<CompteSource>{source}</CompteSource>")
        + (justificatif is null ? "" : $"<Justificatif>{justificatif}</Justificatif>")
        + $"<Motif>{motif}</Motif></OuvertureCompte>";

    [Fact]
    public async Task Un_depot_en_especes_ouvre_le_compte_a_zero_avec_un_depot_attendu_que_le_guichet_efface()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 10_000m);

        var reponse = await ContexteConseil.PostAvecCleAsync(c.ConseilA, "api/comptes", Ouverture(client.Id), Guid.NewGuid());
        var xml = await ContexteConseil.XmlAsync(reponse, HttpStatusCode.Created);
        var numero = xml.Element("NumeroCompte")!.Value;

        Assert.Equal("0", xml.Element("Solde")!.Value);
        Assert.Equal("50000", xml.Element("DepotInitialAttendu")!.Value);
        Assert.Equal("Épargne projet", xml.Element("Intitule")!.Value);
        Assert.Null(xml.Element("ReferenceVirement"));

        // Visible dans le DTO du guichet et dans la fiche, puis effacé par un dépôt ordinaire.
        var guichet = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync($"api/guichet/comptes/{numero}"));
        Assert.Equal("50000", UsineApi.Valeur(guichet, "DepotInitialAttendu"));
        var fiche = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, $"clients/{client.Id}")));
        Assert.Equal("50000", fiche.Element("Comptes")!.Elements().Single(x => x.Element("Numero")!.Value == numero).Element("DepotInitialAttendu")!.Value);

        await c.Guichet.PostAsync("api/guichet/caisse/ouvrir", UsineApi.Xml("<OuvertureCaisse><FondsOuverture>1000000</FondsOuverture></OuvertureCaisse>"));
        var depot = await c.Guichet.PostAsync("api/guichet/operations", UsineApi.Xml(
            $"<OperationGuichet><Cle>{Guid.NewGuid()}</Cle><NumeroCompte>{numero}</NumeroCompte><Sens>Depot</Sens><Montant>50000</Montant></OperationGuichet>"));
        Assert.Equal(HttpStatusCode.Created, depot.StatusCode);

        var apres = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync($"api/guichet/comptes/{numero}"));
        Assert.Null(apres.Element("DepotInitialAttendu"));
        Assert.Equal("50000", UsineApi.Valeur(apres, "Solde"));
        var enBase = await c.Usine.BaseAsync(db => db.Comptes.AsNoTracking().SingleAsync(x => x.NumeroCompte == numero));
        Assert.Null(enBase.DepotInitialAttendu);
    }

    [Fact]
    public async Task Un_depot_attendu_est_aussi_efface_quand_le_comptable_valide_le_depot()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        var xml = await ContexteConseil.XmlAsync(await c.ConseilA.PostAsync("api/comptes", UsineApi.Xml(Ouverture(client.Id, depot: 5_000_000m))), HttpStatusCode.Created);
        var numero = xml.Element("NumeroCompte")!.Value;
        await c.Guichet.PostAsync("api/guichet/caisse/ouvrir", UsineApi.Xml("<OuvertureCaisse><FondsOuverture>1000000</FondsOuverture></OuvertureCaisse>"));

        // Au-delà du seuil : en attente, l'attente reste ; la validation l'efface.
        await c.Guichet.PostAsync("api/guichet/operations", UsineApi.Xml(
            $"<OperationGuichet><Cle>{Guid.NewGuid()}</Cle><NumeroCompte>{numero}</NumeroCompte><Sens>Depot</Sens><Montant>5000000</Montant><Motif>Dépôt initial de l'ouverture du compte épargne.</Motif></OperationGuichet>"));
        Assert.Equal("5000000", UsineApi.Valeur(await UsineApi.LireXmlAsync(await c.Guichet.GetAsync($"api/guichet/comptes/{numero}")), "DepotInitialAttendu"));
        var transaction = await c.Usine.BaseAsync(db => db.Transactions.AsNoTracking().SingleAsync());
        var validation = await c.Compta.PostAsync($"api/transactions/{transaction.Id}/valider", UsineApi.Xml("<Decision></Decision>"));
        Assert.Equal(HttpStatusCode.OK, validation.StatusCode);

        Assert.Null((await UsineApi.LireXmlAsync(await c.Guichet.GetAsync($"api/guichet/comptes/{numero}"))).Element("DepotInitialAttendu"));
    }

    [Fact]
    public async Task Un_virement_sous_le_seuil_est_execute_tout_de_suite_au_dessus_il_attend_le_comptable()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, source) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 9_000_000m);

        var petit = await ContexteConseil.XmlAsync(await c.ConseilA.PostAsync("api/comptes", UsineApi.Xml(Ouverture(client.Id, depot: 200_000m, origine: "Virement", source: source.NumeroCompte))), HttpStatusCode.Created);
        Assert.Equal("200000", petit.Element("Solde")!.Value);
        Assert.Equal("Executee", petit.Element("StatutVirement")!.Value);
        Assert.Null(petit.Element("DepotInitialAttendu"));
        var gros = await ContexteConseil.XmlAsync(await c.ConseilA.PostAsync("api/comptes", UsineApi.Xml(Ouverture(client.Id, depot: 3_000_000m, origine: "Virement", source: source.NumeroCompte, intitule: "Gros projet"))), HttpStatusCode.Created);
        Assert.Equal("0", gros.Element("Solde")!.Value);
        Assert.Equal("EnAttente", gros.Element("StatutVirement")!.Value);

        var comptes = await c.Usine.BaseAsync(db => db.Comptes.AsNoTracking().ToListAsync());
        Assert.Equal(8_800_000m, comptes.Single(x => x.Id == source.Id).Solde); // seul le petit virement a bougé
        var transactions = await c.Usine.BaseAsync(db => db.Transactions.AsNoTracking().OrderBy(t => t.DateOperation).ToListAsync());
        Assert.Equal(2, transactions.Count);
        Assert.All(transactions, t => { Assert.Equal(TypeTransaction.Virement, t.Type); Assert.Equal(c.A.Id, t.EmployeId); Assert.Equal(source.Id, t.CompteSourceId); });
        Assert.Contains(transactions, t => t.Statut == StatutTransaction.EnAttente && t.Montant == 3_000_000m);

        // Le comptable décide ensuite (quatre yeux : ce n'est pas le conseiller).
        var enAttente = transactions.Single(t => t.Statut == StatutTransaction.EnAttente);
        Assert.Equal(HttpStatusCode.OK, (await c.Compta.PostAsync($"api/transactions/{enAttente.Id}/valider", UsineApi.Xml("<Decision></Decision>"))).StatusCode);
        var numeroGros = gros.Element("NumeroCompte")!.Value;
        Assert.Equal(3_000_000m, (await c.Usine.BaseAsync(db => db.Comptes.AsNoTracking().SingleAsync(x => x.NumeroCompte == numeroGros))).Solde);
    }

    [Fact]
    public async Task Les_refus_d_un_virement_d_ouverture_sont_distinguables_et_ne_creent_rien()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, courant) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 100_000m);
        var epargne = await c.AjouterCompteAsync(client, TypeCompte.Epargne, 500_000m);
        var bloque = await c.AjouterCompteAsync(client, TypeCompte.Courant, 500_000m, bloque: true);
        var (_, dAutrui) = await c.AjouterClientAsync(c.A, "Koffi", "Zinsou", solde: 900_000m);

        async Task<(HttpStatusCode, string?)> EnvoyerAsync(string source, decimal depot = 50_000m) =>
            Reduit(await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync("api/comptes", UsineApi.Xml(Ouverture(client.Id, depot: depot, origine: "Virement", source: source)))));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "SoldeInsuffisant"), await EnvoyerAsync(courant.NumeroCompte, 150_000m));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "CompteSourceInvalide"), await EnvoyerAsync(epargne.NumeroCompte));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "CompteSourceInvalide"), await EnvoyerAsync(dAutrui.NumeroCompte));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "CompteSourceInvalide"), await EnvoyerAsync("INCONNU"));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "CompteBloque"), await EnvoyerAsync(bloque.NumeroCompte));
        Assert.Equal(0, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
        Assert.Equal(4, await c.Usine.BaseAsync(db => db.Comptes.CountAsync()));
    }

    [Fact]
    public async Task Les_regles_d_ouverture_portent_sur_le_type_professionnel_le_depot_le_motif_et_le_portefeuille()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (particulier, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        var (societe, _) = await c.AjouterClientAsync(c.A, "", "Atlantique SARL", TypeClient.Professionnel, typeCompte: TypeCompte.Professionnel);
        var (etranger, _) = await c.AjouterClientAsync(c.B, "Awa", "Houénou");
        async Task<HttpResponseMessage> EnvoyerAsync(string corps) => await c.ConseilA.PostAsync("api/comptes", UsineApi.Xml(corps));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "TypeCompteIncoherent"),
            Reduit(await OutilsGuichet.RefusAsync(await EnvoyerAsync(Ouverture(particulier.Id, "Professionnel", justificatif: "RB/1")))));
        Assert.Equal(HttpStatusCode.BadRequest, (await EnvoyerAsync(Ouverture(societe.Id, "Professionnel"))).StatusCode); // justificatif manquant
        Assert.Equal(HttpStatusCode.BadRequest, (await EnvoyerAsync(Ouverture(particulier.Id, depot: 9_999m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnvoyerAsync(Ouverture(particulier.Id, depot: 100_000_001m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnvoyerAsync(Ouverture(particulier.Id, motif: "court"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnvoyerAsync(Ouverture(particulier.Id, origine: "Virement"))).StatusCode); // sans compte source
        Assert.Equal(HttpStatusCode.BadRequest, (await EnvoyerAsync(Ouverture(particulier.Id).Replace("<Origine>Especes</Origine>", ""))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await EnvoyerAsync(Ouverture(etranger.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Guichet.PostAsync("api/comptes", UsineApi.Xml(Ouverture(particulier.Id)))).StatusCode);

        var ok = await ContexteConseil.XmlAsync(await EnvoyerAsync(Ouverture(societe.Id, "Professionnel", justificatif: "RB/COT/21 B 1234", intitule: "Compte d'exploitation")), HttpStatusCode.Created);
        Assert.Equal("Professionnel", ok.Element("Type")!.Value);
        Assert.Equal("RB/COT/21 B 1234", (await c.Usine.BaseAsync(db => db.Comptes.AsNoTracking().SingleAsync(x => x.NumeroCompte == ok.Element("NumeroCompte")!.Value))).Justificatif);
        // L'administrateur ouvre dans n'importe quel portefeuille.
        Assert.Equal(HttpStatusCode.Created, (await c.AdminHttp.PostAsync("api/comptes", UsineApi.Xml(Ouverture(etranger.Id)))).StatusCode);
    }

    [Fact]
    public async Task L_ouverture_est_idempotente_et_le_motif_va_a_l_audit()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, source) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 1_000_000m);
        var cle = Guid.NewGuid();
        var corps = Ouverture(client.Id, depot: 200_000m, origine: "Virement", source: source.NumeroCompte);

        var premiere = await ContexteConseil.XmlAsync(await ContexteConseil.PostAvecCleAsync(c.ConseilA, "api/comptes", corps, cle), HttpStatusCode.Created);
        var rejeu = await ContexteConseil.XmlAsync(await ContexteConseil.PostAvecCleAsync(c.ConseilA, "api/comptes", corps, cle));
        var autre = await OutilsGuichet.RefusAsync(await ContexteConseil.PostAvecCleAsync(c.ConseilA, "api/comptes", Ouverture(client.Id, intitule: "Autre libellé"), cle));

        Assert.Equal(premiere.Element("NumeroCompte")!.Value, rejeu.Element("NumeroCompte")!.Value);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "CleUtilisee"), Reduit(autre));
        Assert.Equal(2, await c.Usine.BaseAsync(db => db.Comptes.CountAsync()));
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.Transactions.CountAsync())); // un seul virement
        Assert.Equal(800_000m, (await c.Usine.BaseAsync(db => db.Comptes.AsNoTracking().SingleAsync(x => x.Id == source.Id))).Solde);
        var ligne = (await c.JournalAsync()).First(l => l.Action == "POST api/comptes");
        Assert.Equal("Ouverture demandée par le client au guichet.", ligne.Motif);
        Assert.Equal(client.Id, ligne.ClientId);
        Assert.False(ligne.Sensible);
    }

    // ---------- Coordonnées ----------

    private static HttpContent Coordonnees(string telephone, string email, string adresse, string motif = "Le client a changé de numéro et d'adresse.") =>
        UsineApi.Xml($"<ModificationCoordonnees><Telephone>{telephone}</Telephone><Email>{email}</Email><Adresse>{adresse}</Adresse><Motif>{motif}</Motif></ModificationCoordonnees>");

    [Fact]
    public async Task Modifier_les_coordonnees_liste_les_champs_changes_sans_jamais_inscrire_les_valeurs()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", telephone: "+229 01 97 45 45 12", email: "ancien@test.bj");

        var reponse = await c.ConseilA.PutAsync($"api/clients/{client.Id}/coordonnees", Coordonnees("+229 01 66 77 88 99", client.Email, "Porto-Novo, Ouando"));
        var xml = await ContexteConseil.XmlAsync(reponse);

        Assert.Equal(["téléphone", "adresse"], xml.Element("ChampsChanges")!.Elements().Select(e => e.Value).ToArray());
        var enBase = await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync());
        Assert.Equal("+229 01 66 77 88 99", enBase.Telephone);
        Assert.Equal("2290166778899", enBase.TelephoneChiffres);
        Assert.Equal("Porto-Novo, Ouando", enBase.Adresse);
        var audit = (await c.JournalAsync()).Single(l => l.Action == "PUT api/clients/{id:guid}/coordonnees");
        Assert.True(audit.Sensible);
        Assert.Equal(client.Id, audit.ClientId);
        Assert.Equal("Le client a changé de numéro et d'adresse.", audit.Motif);
        Assert.Contains("champs=téléphone, adresse", audit.Ressource);
        var tout = audit.Ressource + audit.Action + audit.Motif + audit.Recherche + audit.Libelle;
        Assert.DoesNotContain("66 77 88", tout);
        Assert.DoesNotContain("Ouando", tout);
        Assert.DoesNotContain("ancien@test.bj", tout);

        var fiche = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, $"clients/{client.Id}")));
        Assert.Contains(fiche.Element("Journal")!.Elements(), e => e.Element("Action")!.Value == "Modification des coordonnées d'un client (téléphone, adresse)");
    }

    [Fact]
    public async Task Des_coordonnees_identiques_sont_un_409_et_le_motif_le_portefeuille_et_le_role_sont_controles()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", telephone: "+229 01 97 45 45 12", email: "elodie@test.bj");
        var (etranger, _) = await c.AjouterClientAsync(c.B, "Awa", "Houénou");

        var identiques = await c.ConseilA.PutAsync($"api/clients/{client.Id}/coordonnees", Coordonnees("+229 0197 4545 12", "ELODIE@test.bj", client.Adresse));
        Assert.Equal((HttpStatusCode.Conflict, "CoordonneesInchangees"), Reduit(await OutilsGuichet.RefusAsync(identiques)));
        Assert.Equal(HttpStatusCode.BadRequest, (await c.ConseilA.PutAsync($"api/clients/{client.Id}/coordonnees", Coordonnees("+229 01 66 77 88 99", "a@b.bj", "x", "court"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PutAsync($"api/clients/{etranger.Id}/coordonnees", Coordonnees("+229 01 66 77 88 99", "a@b.bj", "x"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Guichet.PutAsync($"api/clients/{client.Id}/coordonnees", Coordonnees("+229 01 66 77 88 99", "a@b.bj", "x"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.AdminHttp.PutAsync($"api/clients/{etranger.Id}/coordonnees", Coordonnees("+229 01 66 77 88 99", "a@b.bj", "x"))).StatusCode);
        Assert.Equal("+229 01 97 45 45 12", (await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync(x => x.Id == client.Id))).Telephone);
    }

    [Fact]
    public void Le_telephone_est_masque_sauf_ses_quatre_derniers_chiffres()
    {
        Assert.Equal("**** 45 12", Texte.MasquerTelephone("+229 01 97 45 45 12"));
        Assert.Equal("****", Texte.MasquerTelephone("12"));
        Assert.Equal("****", Texte.MasquerTelephone(null));
        Assert.Equal("e****@test.bj", Texte.MasquerCourriel(" elodie@test.bj "));
        Assert.Equal("****", Texte.MasquerCourriel("@test.bj"));
        Assert.Equal("****", Texte.MasquerCourriel(null));
        Assert.Equal("2290197454512", Texte.Chiffres("+229 01 97 45 45 12"));
    }

    /// <summary>
    /// Forme réelle d'une 400 de validation, lue par le back-office (XmlApiClient) : ProblemDetails XML (urn:ietf:rfc:7807) dont les
    /// messages sont sous l'élément « MVC-Errors », un sous-élément par champ.
    /// </summary>
    [Fact]
    public async Task Une_400_de_validation_porte_les_messages_par_champ_sous_MVC_Errors()
    {
        await using var c = await ContexteConseil.CreerAsync();

        var reponse = await c.ConseilA.PostAsync("api/clients", UsineApi.Xml(NouveauClient(prenom: null, dateNaissance: "17/05/1990")));
        var texte = await reponse.Content.ReadAsStringAsync();
        var xml = XElement.Parse(texte);

        Assert.True(reponse.StatusCode == HttpStatusCode.BadRequest, texte);
        Assert.Equal("problem", xml.Name.LocalName);
        var erreurs = xml.Elements().Single(e => e.Name.LocalName == "MVC-Errors");
        Assert.Contains(erreurs.Elements(), e => e.Name.LocalName == "Prenom" && e.Value.Contains("prénom"));
        Assert.Contains(erreurs.Elements(), e => e.Name.LocalName == "DateNaissance");
    }
}
