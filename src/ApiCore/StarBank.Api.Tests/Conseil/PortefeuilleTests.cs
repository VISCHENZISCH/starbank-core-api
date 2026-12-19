using System.Net;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Guichet;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Conseil;

/// <summary>Lecture du module Conseil : portefeuille, fiche, comptes, accès en ligne, avec portefeuille étanche.</summary>
public class PortefeuilleTests
{
    private static int Entier(XElement e, string nom) => int.Parse(e.Element(nom)!.Value, System.Globalization.CultureInfo.InvariantCulture);

    private static decimal Decimal(XElement e, string nom) =>
        decimal.Parse(e.Element(nom)!.Value, System.Globalization.CultureInfo.InvariantCulture);

    private static string[] Noms(XElement liste, string conteneur = "Clients") =>
        liste.Element(conteneur)!.Elements().Select(c => c.Element("Nom")!.Value).ToArray();

    // ---------- Portefeuille étanche ----------

    [Fact]
    public async Task Un_conseiller_ne_voit_que_ses_clients()
    {
        await using var c = await ContexteConseil.CreerAsync();
        await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 300_000m);
        await c.AjouterClientAsync(c.A, "Koffi", "Zinsou", solde: 200_000m);
        await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 900_000m);
        await c.AjouterClientAsync(null, "Sans", "Conseiller", solde: 50_000m);

        var xml = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "clients")));

        Assert.Equal(["Dossou", "Zinsou"], Noms(xml));
        Assert.Equal(2, Entier(xml, "Total"));
        Assert.Equal(1, Entier(xml, "Page"));
        var resume = xml.Element("Resume")!;
        Assert.Equal(2, Entier(resume, "Clients"));
        Assert.Equal(500_000m, Decimal(resume, "Encours"));
    }

    [Fact]
    public async Task Un_conseiller_ne_peut_pas_viser_le_portefeuille_d_un_autre_ni_un_guichetier_ou_un_comptable_le_lire()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, compte) = await c.AjouterClientAsync(c.B, "Awa", "Houénou");

        Assert.Equal(HttpStatusCode.Forbidden, (await c.ConseilA.GetAsync(ContexteConseil.Url(c.B, "clients"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.ConseilA.GetAsync(ContexteConseil.Url(c.B, $"clients/{client.Id}"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.ConseilA.GetAsync(ContexteConseil.Url(c.B, "demandes-acces/nombre"))).StatusCode);
        // Dans son propre portefeuille : le client et le compte d'un autre sont introuvables.
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, $"clients/{client.Id}"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, $"comptes/{compte.NumeroCompte}"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Guichet.GetAsync(ContexteConseil.Url(c.A, "clients"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Compta.GetAsync(ContexteConseil.Url(c.A, "clients"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.Usine.ClientXml().GetAsync(ContexteConseil.Url(c.A, "clients"))).StatusCode);
    }

    [Fact]
    public async Task L_administrateur_voit_tous_les_portefeuilles_ou_celui_d_un_conseiller()
    {
        await using var c = await ContexteConseil.CreerAsync();
        await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        await c.AjouterClientAsync(c.B, "Awa", "Houénou");
        await c.AjouterClientAsync(null, "Sans", "Conseiller");

        var tous = await ContexteConseil.XmlAsync(await c.AdminHttp.GetAsync(ContexteConseil.Url(c.Admin, "clients")));
        var aussi = await ContexteConseil.XmlAsync(await c.AdminHttp.GetAsync($"api/conseillers/{Guid.Empty}/clients"));
        var deB = await ContexteConseil.XmlAsync(await c.AdminHttp.GetAsync(ContexteConseil.Url(c.B, "clients")));

        Assert.Equal(3, Entier(tous, "Total"));
        Assert.Equal(3, Entier(aussi, "Total"));
        Assert.Equal(["Houénou"], Noms(deB));
    }

    // ---------- Liste : filtres, recherche, pages ----------

    [Fact]
    public async Task Le_portefeuille_se_filtre_par_type_et_acces_et_se_cherche_sans_accents()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (elodie, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        var (societe, _) = await c.AjouterClientAsync(c.A, "", "Atlantique SARL", TypeClient.Professionnel, typeCompte: TypeCompte.Professionnel);
        var (koffi, _) = await c.AjouterClientAsync(c.A, "Koffi", "Zinsou");
        await c.AjouterAccesAsync(elodie, EtatAcces.Actif);
        await c.AjouterAccesAsync(koffi, EtatAcces.Gele);
        string Url(string requete) => ContexteConseil.Url(c.A, "clients?" + requete);

        async Task<string[]> NomsAsync(string requete) => Noms(await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(Url(requete))));

        Assert.Equal(["Atlantique SARL"], await NomsAsync("filtre=Professionnels"));
        Assert.Equal(["Dossou", "Zinsou"], await NomsAsync("filtre=Particuliers"));
        Assert.Equal(["Dossou"], await NomsAsync("filtre=AccesActif"));
        Assert.Equal(["Zinsou"], await NomsAsync("filtre=AccesGele"));
        Assert.Equal(["Atlantique SARL"], await NomsAsync("filtre=SansAcces"));
        Assert.Equal(["Dossou"], await NomsAsync("q=elodie"));
        Assert.Equal(["Atlantique SARL"], await NomsAsync($"q={societe.NumeroClient.ToLowerInvariant()}"));
        Assert.Equal(HttpStatusCode.BadRequest, (await c.ConseilA.GetAsync(Url("filtre=Inconnu"))).StatusCode);
    }

    [Fact]
    public async Task Une_page_trop_grande_ramene_la_derniere_page()
    {
        await using var c = await ContexteConseil.CreerAsync();
        for (var i = 0; i < 5; i++) await c.AjouterClientAsync(c.A, "Prenom", $"Nom{i}");

        var page1 = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "clients?page=1&taille=2")));
        var trop = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "clients?page=99&taille=2")));

        Assert.Equal(["Nom0", "Nom1"], Noms(page1));
        Assert.Equal(5, Entier(page1, "Total"));
        Assert.Equal(["Nom4"], Noms(trop));
        Assert.Equal(3, Entier(trop, "Page"));
        Assert.Equal(2, Entier(trop, "Taille"));
    }

    [Fact]
    public async Task Le_resume_du_portefeuille_compte_le_mois_les_acces_les_demandes_et_la_variation_de_l_encours()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var ancien = c.Maintenant.AddMonths(-3);
        // Ancien client : compte courant de 900 000 avant le mois, plus un dépôt de 100 000 exécuté ce mois-ci.
        var (vieux, compteVieux) = await c.AjouterClientAsync(c.A, "Koffi", "Zinsou", solde: 1_000_000m, creeLe: ancien);
        await c.AjouterOperationAsync(compteVieux, TypeTransaction.Depot, 100_000m, c.Maintenant);
        await c.AjouterOperationAsync(compteVieux, TypeTransaction.Depot, 7_000_000m, c.Maintenant, statut: StatutTransaction.EnAttente); // sans mouvement
        // Nouveau client du mois, avec un compte épargne ouvert ce mois-ci.
        var (recent, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        await c.AjouterCompteAsync(recent, TypeCompte.Epargne);
        await c.AjouterAccesAsync(vieux, EtatAcces.Actif);
        await c.AjouterDemandeAsync(recent);
        // Autre portefeuille : n'entre dans aucun chiffre.
        var (autre, compteAutre) = await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 5_000_000m);
        await c.AjouterOperationAsync(compteAutre, TypeTransaction.Depot, 5_000_000m, c.Maintenant);
        await c.AjouterAccesAsync(autre, EtatAcces.Actif);
        await c.AjouterDemandeAsync(autre);

        var xml = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "clients")));
        var r = xml.Element("Resume")!;

        Assert.Equal(2, Entier(r, "Clients"));
        Assert.Equal(1, Entier(r, "NouveauxClientsMois"));
        Assert.Equal(1_000_000m, Decimal(r, "Encours"));
        Assert.Equal(11.1m, Decimal(r, "VariationEncoursMensuellePourcent")); // 100 000 sur 900 000
        Assert.Equal(2, Entier(r, "ComptesOuvertsMois")); // le compte d'Élodie et son épargne (celui de Koffi date de plus de 3 mois)
        Assert.Equal(1, Entier(r, "ComptesEpargneOuvertsMois"));
        Assert.Equal(1, Entier(r, "AccesEnLigneActifs"));
        Assert.Equal(1, Entier(r, "DemandesAccesEnAttente"));
        var nombre = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "demandes-acces/nombre")));
        Assert.Equal(1, Entier(nombre, "Nombre"));
    }

    [Fact]
    public async Task Le_resume_d_un_client_porte_comptes_encours_acces_et_derniere_operation()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 400_000m);
        await c.AjouterCompteAsync(client, TypeCompte.Epargne, 100_000m);
        await c.AjouterAccesAsync(client, EtatAcces.Gele);
        var dateOperation = c.Maintenant.AddDays(-2);
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 400_000m, dateOperation);
        await c.AjouterOperationAsync(compte, TypeTransaction.Retrait, 1_000m, c.Maintenant.AddHours(-1), statut: StatutTransaction.EnAttente);

        var xml = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "clients")));
        var ligne = xml.Element("Clients")!.Elements().Single();

        Assert.Equal(2, Entier(ligne, "NombreComptes"));
        Assert.Equal(500_000m, Decimal(ligne, "Encours"));
        Assert.Equal("Gele", ligne.Element("Acces")!.Value);
        Assert.Equal("Particulier", ligne.Element("Type")!.Value);
        Assert.Equal(dateOperation, DateTime.Parse(ligne.Element("DerniereOperation")!.Value, null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime(), TimeSpan.FromSeconds(1));
    }

    // ---------- Fiche ----------

    [Fact]
    public async Task La_fiche_rassemble_comptes_operations_acces_coordonnees_referent_et_journal()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 400_000m, creeLe: new DateTime(2021, 3, 2, 23, 30, 0, DateTimeKind.Utc), piece: "AB123456");
        var epargne = await c.AjouterCompteAsync(client, TypeCompte.Epargne, 0m, bloque: true);
        await c.AjouterAccesAsync(client, EtatAcces.Actif, c.Maintenant.AddHours(-3));
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 400_000m, c.Maintenant.AddDays(-5));
        await c.AjouterOperationAsync(compte, TypeTransaction.Virement, 50_000m, c.Maintenant.AddDays(-1), epargne);

        var xml = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, $"clients/{client.Id}")));

        Assert.Equal("Dossou", xml.Element("Client")!.Element("Nom")!.Value);
        Assert.Equal("2021-03-03", xml.Element("ClientDepuis")!.Value); // jour de l'agence (UTC+1)
        Assert.NotNull(xml.Element("IdentiteVerifieeLe"));
        Assert.Equal("Awa Conseil", xml.Element("ConseillerReferent")!.Value);
        var comptes = xml.Element("Comptes")!.Elements().ToList();
        Assert.Equal(2, comptes.Count);
        Assert.Equal("Bloque", comptes.Single(x => x.Element("Type")!.Value == "Epargne").Element("Statut")!.Value);
        var operations = xml.Element("Operations")!.Elements().ToList();
        Assert.Equal(3, operations.Count); // dépôt, virement débité, virement crédité
        Assert.Equal(["Debit", "Credit", "Credit"], operations.Select(o => o.Element("Sens")!.Value).ToArray());
        Assert.Equal([compte.NumeroCompte, epargne.NumeroCompte, compte.NumeroCompte], operations.Select(o => o.Element("Compte")!.Value).ToArray());
        Assert.True(operations.Zip(operations.Skip(1)).All(p => DateTime.Parse(p.First.Element("Date")!.Value) >= DateTime.Parse(p.Second.Element("Date")!.Value)));
        Assert.Equal("Actif", xml.Element("Acces")!.Element("Etat")!.Value);
        Assert.NotNull(xml.Element("Acces")!.Element("DerniereConnexion"));
        var coordonnees = xml.Element("Coordonnees")!;
        Assert.Equal(client.Telephone, coordonnees.Element("Telephone")!.Value);
        Assert.Equal("1990-05-17", coordonnees.Element("DateNaissance")!.Value);
        Assert.Equal(client.Adresse, coordonnees.Element("Adresse")!.Value);
    }

    [Fact]
    public async Task La_consultation_de_la_fiche_entre_au_journal_de_la_fiche_et_les_consultations_proches_sont_regroupees()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        var url = ContexteConseil.Url(c.A, $"clients/{client.Id}");

        await c.ConseilA.GetAsync(url);
        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(5));
        await c.ConseilA.GetAsync(url);
        var fiche = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(url));

        var journal = fiche.Element("Journal")!.Elements().ToList();
        var evenement = Assert.Single(journal); // trois lectures à moins de 15 minutes : une seule ligne
        Assert.Equal("conseil.a", evenement.Element("Auteur")!.Value);
        Assert.Equal("Consultation de la fiche d'un client", evenement.Element("Action")!.Value);
        Assert.Equal("false", evenement.Element("Sensible")!.Value);
        var lignes = await c.JournalAsync();
        Assert.All(lignes.Where(l => l.Action.StartsWith("GET api/conseillers")), l => Assert.Equal(client.Id, l.ClientId));

        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(30));
        await c.ConseilA.GetAsync(url);
        var plusTard = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(url));
        Assert.Equal(2, plusTard.Element("Journal")!.Elements().Count());
    }

    [Fact]
    public async Task Le_journal_de_la_fiche_ne_garde_que_ce_client_les_plus_recents_d_abord()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        var (autre, _) = await c.AjouterClientAsync(c.A, "Koffi", "Zinsou");
        await c.AjouterAccesAsync(client, EtatAcces.Actif);
        await c.AjouterAccesAsync(autre, EtatAcces.Actif);

        await c.ConseilA.PostAsync($"api/clients/{client.Id}/acces-en-ligne/gel", ContexteConseil.Decision());
        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(1));
        await c.ConseilA.PostAsync($"api/clients/{client.Id}/acces-en-ligne/reactivation", ContexteConseil.Decision());
        await c.ConseilA.PostAsync($"api/clients/{autre.Id}/acces-en-ligne/gel", ContexteConseil.Decision());
        await c.ConseilA.PostAsync($"api/clients/{client.Id}/acces-en-ligne/reactivation", ContexteConseil.Decision()); // 409 : absent du journal

        var fiche = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, $"clients/{client.Id}")));
        var actions = fiche.Element("Journal")!.Elements().Select(e => e.Element("Action")!.Value).ToArray();

        Assert.Equal(["Réactivation de l'accès en ligne d'un client", "Gel de l'accès en ligne d'un client"], actions);
        Assert.All(fiche.Element("Journal")!.Elements(), e => Assert.Equal("true", e.Element("Sensible")!.Value));
    }

    // ---------- Comptes ----------

    [Fact]
    public async Task Les_comptes_du_portefeuille_se_filtrent_et_se_resument_sans_ceux_des_autres()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (elodie, compteElodie) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 300_000m);
        var epargne = await c.AjouterCompteAsync(elodie, TypeCompte.Epargne, 200_000m, bloque: true);
        var (societe, comptePro) = await c.AjouterClientAsync(c.A, "", "Atlantique SARL", TypeClient.Professionnel, 1_000_000m, TypeCompte.Professionnel);
        await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 9_000_000m);
        string Url(string requete) => ContexteConseil.Url(c.A, "comptes?" + requete);

        var tous = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(Url("")));
        var r = tous.Element("Resume")!;
        Assert.Equal(3, Entier(r, "Comptes"));
        Assert.Equal(1_500_000m, Decimal(r, "Encours"));
        Assert.Equal(1, Entier(r, "Courants"));
        Assert.Equal(1, Entier(r, "Epargnes"));
        Assert.Equal(1, Entier(r, "Professionnels"));
        Assert.Equal(1, Entier(r, "Bloques"));
        Assert.Equal(3, Entier(tous, "Total"));

        async Task<string[]> NumerosAsync(string requete) =>
            (await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(Url(requete)))).Element("Comptes")!.Elements().Select(x => x.Element("Numero")!.Value).ToArray();

        Assert.Equal([epargne.NumeroCompte], await NumerosAsync("type=Epargne"));
        Assert.Equal([epargne.NumeroCompte], await NumerosAsync("statut=Bloque"));
        Assert.Equal(2, (await NumerosAsync("statut=Actif")).Length);
        Assert.Empty(await NumerosAsync("statut=Cloture"));
        Assert.Equal([comptePro.NumeroCompte], await NumerosAsync("q=atlantique"));
        Assert.Equal([compteElodie.NumeroCompte], await NumerosAsync($"q={compteElodie.NumeroCompte.ToLowerInvariant()}&type=Courant"));
        Assert.Equal(2, (await NumerosAsync($"q={elodie.NumeroClient}")).Length);
        var titulaire = (await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(Url("q=atlantique")))).Element("Comptes")!.Elements().Single();
        Assert.Equal("Atlantique SARL", titulaire.Element("Titulaire")!.Value);
        Assert.Equal(societe.NumeroClient, titulaire.Element("NumeroClient")!.Value);
    }

    [Fact]
    public async Task Le_detail_d_un_compte_donne_titulaire_et_operations_et_reste_dans_le_portefeuille()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 120_000m);
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 120_000m, c.Maintenant.AddDays(-2));
        await c.AjouterOperationAsync(compte, TypeTransaction.Retrait, 20_000m, c.Maintenant.AddDays(-1));
        await c.AjouterOperationAsync(compte, TypeTransaction.Retrait, 3_000m, c.Maintenant, statut: StatutTransaction.EnAttente); // pas encore un mouvement

        var xml = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, $"comptes/{compte.NumeroCompte}")));

        Assert.Equal(compte.NumeroCompte, xml.Element("Compte")!.Element("Numero")!.Value);
        Assert.Equal("Dossou", xml.Element("Titulaire")!.Element("Nom")!.Value);
        var operations = xml.Element("Operations")!.Elements().ToList();
        Assert.Equal(2, operations.Count);
        Assert.Equal("Debit", operations[0].Element("Sens")!.Value);
        Assert.Equal("Credit", operations[1].Element("Sens")!.Value);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "comptes/INCONNU"))).StatusCode);
        var lignes = await c.JournalAsync();
        Assert.Contains(lignes, l => l.Action == "GET api/conseillers/{id:guid}/comptes/{numero}" && l.ClientId == client.Id);
    }

    // ---------- Accès en ligne ----------

    [Fact]
    public async Task Les_acces_en_ligne_donnent_les_chiffres_les_demandes_les_plus_anciennes_d_abord_et_les_acces_pagines()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (a1, _) = await c.AjouterClientAsync(c.A, "Aïcha", "Adjovi");
        var (a2, _) = await c.AjouterClientAsync(c.A, "Bruno", "Bocovo");
        var (a3, _) = await c.AjouterClientAsync(c.A, "Carine", "Capo");
        var (d1, _) = await c.AjouterClientAsync(c.A, "Didier", "Dossou");
        var (d2, _) = await c.AjouterClientAsync(c.A, "Estelle", "Egbo");
        var (etranger, _) = await c.AjouterClientAsync(c.B, "Awa", "Houénou");
        await c.AjouterAccesAsync(a1, EtatAcces.Actif);
        await c.AjouterAccesAsync(a2, EtatAcces.Actif);
        await c.AjouterAccesAsync(a3, EtatAcces.Gele);
        await c.AjouterAccesAsync(etranger, EtatAcces.Actif);
        await c.AjouterDemandeAsync(d2, c.Maintenant.AddHours(-1));
        await c.AjouterDemandeAsync(d1, c.Maintenant.AddDays(-2), "Agence");
        await c.AjouterDemandeAsync(etranger);

        var xml = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "acces-en-ligne?etat=Actifs&taille=1&page=2")));

        Assert.Equal(2, Entier(xml, "Actifs"));
        Assert.Equal(1, Entier(xml, "Geles"));
        Assert.Equal(2, Entier(xml, "Total"));
        Assert.Equal(2, Entier(xml, "Page"));
        Assert.Equal(["Bocovo"], xml.Element("Acces")!.Elements().Select(e => e.Element("Client")!.Element("Nom")!.Value).ToArray());
        var demandes = xml.Element("Demandes")!.Elements().ToList();
        Assert.Equal(["Dossou", "Egbo"], demandes.Select(e => e.Element("Client")!.Element("Nom")!.Value).ToArray());
        Assert.Equal("Agence", demandes[0].Element("Canal")!.Value);
        Assert.Equal("true", demandes[0].Element("IdentiteVerifiee")!.Value);

        var geles = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "acces-en-ligne?etat=Geles&q=capo")));
        Assert.Equal(["Capo"], geles.Element("Acces")!.Elements().Select(e => e.Element("Client")!.Element("Nom")!.Value).ToArray());
        Assert.Equal(1, Entier(geles, "Total"));
    }

    [Fact]
    public async Task Les_lectures_du_conseil_sont_classees_dans_l_audit()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");

        await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "clients"));
        await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, $"clients/{client.Id}"));
        await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "comptes"));
        await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "acces-en-ligne"));
        await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "demandes-acces/nombre"));

        var lignes = (await c.JournalAsync()).Where(l => l.Action.StartsWith("GET api/conseillers")).ToList();
        Assert.Equal(5, lignes.Count);
        Assert.All(lignes, l => Assert.NotEqual(l.Action, l.Libelle));
        Assert.All(lignes, l => Assert.False(l.Sensible));
    }
}
