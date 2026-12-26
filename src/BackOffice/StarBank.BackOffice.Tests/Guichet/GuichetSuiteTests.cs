using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Conseil.Clients;
using StarBank.BackOffice.Guichet.ApiCore;
using StarBank.BackOffice.Guichet.Operations;

namespace StarBank.BackOffice.Tests.Guichet;

/// <summary>Suite du lot Guichet : écart figé à la clôture, décisions après la clôture, longueur de pièce.</summary>
public class GuichetSuiteTests
{
    private static readonly Guichetier Moi = new(Guid.NewGuid(), "guichet.01");
    private static readonly DateOnly Jour = new(2026, 12, 18);

    /// <summary>Vendredi 18 décembre 2026, 18 h 00 à l'agence (UTC+1).</summary>
    private static readonly DateTimeOffset Maintenant = new(2026, 12, 18, 17, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset A(int heure, int minute = 0) => new(2026, 12, 18, heure - 1, minute, 0, TimeSpan.Zero);

    private static OperationGuichet Op(string reference, SensGuichet sens, decimal montant, StatutOperationGuichet statut,
        DateTimeOffset saisie, DateTimeOffset? decide = null) =>
        new(reference, "CPT-0091", "Akpédjé Houénou", sens, montant, statut, saisie, null, null, decide);

    // ---------- Contrat XML ----------

    private sealed class FauxServeur(string xml) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") });
    }

    private sealed class Horloge : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Maintenant;
    }

    [Theory]
    [InlineData(5_000_000, 7_080_000, "manquant de 2\u00A0080\u00A0000 F")]
    [InlineData(4_800_000, 2_000_000, "excédent de 2\u00A0800\u00A0000 F")]
    [InlineData(5_000_000, 5_000_000, "aucun écart")]
    public void Le_message_de_cloture_garde_le_F_des_francs_en_majuscule(int comptees, int attendues, string fin) =>
        Assert.EndsWith(fin, VueCaisse.MessageCloture(comptees, attendues));

    [Fact]
    public async Task L_api_http_lit_l_ecart_fige_et_la_date_de_decision()
    {
        var api = new HttpGuichetApi(new HttpClient(new FauxServeur(
            """
            <Caisse><Jour>2026-12-18</Jour><Statut>Cloturee</Statut><FondsOuverture>5000000</FondsOuverture>
            <OuverteLe>2026-12-18T07:00:00Z</OuverteLe><ClotureeLe>2026-12-18T16:00:00Z</ClotureeLe>
            <EspecesComptees>6500000</EspecesComptees><EspecesAttenduesCloture>6550000.5</EspecesAttenduesCloture>
            <Operations>
              <Operation><Reference>GUI-2</Reference><NumeroCompte>CPT-0091</NumeroCompte><Titulaire>Akpédjé Houénou</Titulaire><Sens>Depot</Sens>
                <Montant>1500000</Montant><Statut>Rejetee</Statut><SaisieLe>2026-12-18T10:00:00Z</SaisieLe><DecideLe>2026-12-18T16:30:00Z</DecideLe>
                <MotifRejet>Origine non justifiée</MotifRejet></Operation>
              <Operation><Reference>GUI-1</Reference><NumeroCompte>CPT-0091</NumeroCompte><Titulaire>Akpédjé Houénou</Titulaire><Sens>Depot</Sens>
                <Montant>100000</Montant><Statut>Executee</Statut><SaisieLe>2026-12-18T09:00:00Z</SaisieLe></Operation>
            </Operations></Caisse>
            """)) { BaseAddress = new Uri("https://api-core.test/") }, new Horloge());

        var c = await api.LireCaisseAsync(Moi, CancellationToken.None);

        Assert.Equal(6_550_000.5m, c.EspecesAttenduesCloture);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 16, 30, 0, TimeSpan.Zero), c.Operations[0].DecideLe);
        Assert.Null(c.Operations[1].DecideLe);
    }

    [Fact]
    public async Task Sans_ces_elements_l_api_http_les_laisse_nuls()
    {
        var api = new HttpGuichetApi(new HttpClient(new FauxServeur(
            "<Caisse><Jour>2026-12-18</Jour><Statut>Ouverte</Statut><FondsOuverture>1</FondsOuverture><Operations /></Caisse>"))
            { BaseAddress = new Uri("https://api-core.test/") }, new Horloge());

        Assert.Null((await api.LireCaisseAsync(Moi, CancellationToken.None)).EspecesAttenduesCloture);
    }

    // ---------- Vue ----------

    private static CaisseDuJour Cloturee(decimal? attendues, params OperationGuichet[] operations) =>
        new(Jour, StatutCaisse.Cloturee, 5_000_000m, operations, A(8), A(17), 6_500_000m, attendues);

    [Fact]
    public void Une_caisse_cloturee_affiche_l_ecart_fige_de_l_api()
    {
        // Le dépôt de 1 500 000 F était en attente à la clôture ; la comptabilité l'a rejeté ensuite.
        var operations = new[]
        {
            Op("GUI-2", SensGuichet.Depot, 1_500_000m, StatutOperationGuichet.Rejetee, A(10), A(17, 30)),
            Op("GUI-1", SensGuichet.Depot, 100_000m, StatutOperationGuichet.Executee, A(9)),
        };

        var vue = VueCaisse.Depuis(Cloturee(6_600_000m, operations), Maintenant, null);

        // Écart = comptées (6 500 000) − attendues figées (6 600 000) : un manquant de 100 000 F, quoi que la comptabilité ait décidé.
        Assert.Equal(6_600_000m, vue.EspecesAttenduesMontant);
        Assert.Equal("6\u00A0600\u00A0000 F", vue.Cloture!.Attendues);
        Assert.Equal("Manquant de 100\u00A0000 F", vue.Cloture.Libelle);
        Assert.Equal(StatutPastille.Erreur, vue.Cloture.Pastille);
        Assert.Equal("−100\u00A0000 F", vue.Cloture.Ecart);
        Assert.Equal("6\u00A0600\u00A0000 F", vue.EspecesAttendues!.Montant);
        Assert.Empty(vue.Especes);
    }

    [Fact]
    public void Les_operations_decidees_apres_la_cloture_sont_listees_a_part_sans_changer_l_ecart()
    {
        var operations = new[]
        {
            Op("GUI-4", SensGuichet.Retrait, 1_200_000m, StatutOperationGuichet.Validee, A(11), A(17, 45)),
            Op("GUI-3", SensGuichet.Depot, 1_500_000m, StatutOperationGuichet.Rejetee, A(10), A(17, 30)),
            Op("GUI-2", SensGuichet.Depot, 300_000m, StatutOperationGuichet.Validee, A(9), A(16, 10)), // décidée avant la clôture
            Op("GUI-1", SensGuichet.Depot, 100_000m, StatutOperationGuichet.Executee, A(8, 30)),
            Op("GUI-0", SensGuichet.Depot, 2_000_000m, StatutOperationGuichet.EnAttente, A(8, 40)),     // pas encore décidée
        };
        var avant = VueCaisse.Depuis(Cloturee(6_550_000m, operations), Maintenant, null);

        var apres = avant.ApresCloture;

        Assert.Equal(["GUI-4", "GUI-3"], apres.Select(o => o.Reference)); // la plus récente décision d'abord
        Assert.Equal(("17:45", "Retrait d'espèces", "−1\u00A0200\u00A0000 F", "Validée", StatutPastille.Ok, false),
            (apres[0].HeureDecision, apres[0].Libelle, apres[0].Montant, apres[0].Statut, apres[0].Pastille, apres[0].Credit));
        Assert.Equal(("Rejetée", StatutPastille.Erreur, true), (apres[1].Statut, apres[1].Pastille, apres[1].Credit));
        Assert.Equal("6\u00A0550\u00A0000 F", avant.Cloture!.Attendues);
        Assert.Equal("Manquant de 50\u00A0000 F", avant.Cloture.Libelle);
    }

    [Fact]
    public void Une_caisse_ouverte_ou_sans_ecart_fige_garde_le_calcul_courant_et_aucune_liste_apres_cloture()
    {
        var operations = new[]
        {
            Op("GUI-3", SensGuichet.Depot, 1_500_000m, StatutOperationGuichet.EnAttente, A(10)),
            Op("GUI-2", SensGuichet.Retrait, 50_000m, StatutOperationGuichet.Executee, A(9, 30)),
            Op("GUI-1", SensGuichet.Depot, 100_000m, StatutOperationGuichet.Validee, A(9), A(9, 20)),
        };
        var ouverte = VueCaisse.Depuis(new CaisseDuJour(Jour, StatutCaisse.Ouverte, 5_000_000m, operations, A(8)), Maintenant, null);
        Assert.Equal(6_550_000m, ouverte.EspecesAttenduesMontant);
        Assert.NotEmpty(ouverte.Especes);
        // L'histogramme part du fonds et finit au montant attendu ; une caisse clôturée n'en a pas.
        Assert.Equal(("5\u00A0000\u00A0000\u00A0F", "6\u00A0550\u00A0000\u00A0F"), (N(ouverte.Mouvements!.Colonnes[0].Valeur), N(ouverte.Mouvements.Colonnes[^1].Valeur)));
        Assert.Null(VueCaisse.Depuis(Cloturee(null, operations), Maintenant, null).Mouvements);
        static string N(string v) => v.Replace(' ', '\u00A0').Replace('\u202F', '\u00A0');
        Assert.Empty(ouverte.ApresCloture);

        // Ancienne clôture sans chiffre figé : repli sur le calcul courant.
        var ancienne = VueCaisse.Depuis(Cloturee(null, operations), Maintenant, null);
        Assert.Equal(6_550_000m, ancienne.EspecesAttenduesMontant);
        Assert.Equal(6_550_000m, VueCaisse.CalculerEspecesAttendues(5_000_000m, operations));
    }

    [Fact]
    public void Un_retrait_de_la_veille_paye_aujourd_hui_apparait_dans_le_calcul()
    {
        var reglement = Op("GUI-9", SensGuichet.Retrait, 1_200_000m, StatutOperationGuichet.Validee, A(9).AddDays(-1), A(9));
        var vue = VueCaisse.Depuis(new CaisseDuJour(Jour, StatutCaisse.Ouverte, 5_000_000m, [], A(8),
            EspecesAttendues: 3_800_000m, Reglements: [reglement]), Maintenant, null);

        Assert.Equal(3_800_000m, vue.EspecesAttenduesMontant);
        var ligne = vue.Especes.Single(l => l.Libelle == "Opérations des jours précédents");
        Assert.Equal("−1\u00A0200\u00A0000 F", ligne.Montant);
        Assert.Contains("GUI-9", ligne.Note);
    }

    // ---------- Fake ----------

    [Fact]
    public async Task Fake_fige_les_especes_attendues_a_la_cloture()
    {
        var api = new FakeGuichetApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var guichetier = new Guichetier(Guid.NewGuid(), FakeGuichetApi.GuichetierDemo);

        var avant = await api.LireCaisseAsync(guichetier, CancellationToken.None);
        Assert.Null(avant.EspecesAttenduesCloture);

        var r = await api.CloturerCaisseAsync(guichetier, 5_000_000m, CancellationToken.None);

        // 5 000 000 de fonds + 225 000 de dépôts exécutés + 2 350 000 de dépôt en attente − 2 095 000 de retraits payés.
        Assert.Equal(5_480_000m, r.Caisse!.EspecesAttenduesCloture);
        Assert.Equal(5_480_000m, (await api.LireCaisseAsync(guichetier, CancellationToken.None)).EspecesAttenduesCloture);
        Assert.Equal(VueCaisse.CalculerEspecesAttendues(avant.FondsOuverture, avant.Operations), r.Caisse.EspecesAttenduesCloture);
        Assert.All(avant.Operations.Where(o => o.Statut is StatutOperationGuichet.Validee or StatutOperationGuichet.Rejetee),
            o => Assert.NotNull(o.DecideLe));
    }

    // ---------- Longueur du numéro de pièce ----------

    private static readonly CompteGuichet Compte = new("CPT-0200", "Koffi Zinsou", TypeCompteGuichet.Courant, 900_000m,
        StatutCompteGuichet.Actif, new PieceEnregistree(TypePiece.Passeport, "5678"));

    [Theory]
    [InlineData("A-12", false)]       // 3 caractères
    [InlineData("a b-1 2", false)]    // 4 caractères une fois normalisé
    [InlineData("A5678", true)]       // 5 : le minimum
    [InlineData("a-5 678", true)]
    public void Au_guichet_la_longueur_de_la_piece_se_compte_apres_normalisation(string saisie, bool accepte)
    {
        var v = VueOperation.Valider(new SaisieOperation("50000", "passeport", saisie, null), SensGuichet.Retrait, Compte, Guid.NewGuid());

        Assert.Equal(accepte, !v.Erreurs.ContainsKey(nameof(SaisieOperation.NumeroPiece)));
    }

    [Theory]
    [InlineData("AB-1", false)]       // 3 caractères
    [InlineData("A B-1 2", false)]    // 4 caractères une fois normalisé (7 avec espaces et tiret)
    [InlineData("ab 12 3", true)]     // 5 une fois normalisé
    [InlineData("B7654321", true)]
    public void Au_conseil_la_longueur_de_la_piece_se_compte_apres_normalisation(string numero, bool accepte)
    {
        var saisie = new SaisieClient("Fatou", "Sagbo", "1990-05-12", "cni", numero, null, null, "01 96 11 22 33", "", "Cotonou", "courant", true);

        var v = VueNouveauClient.Valider(StarBank.BackOffice.Conseil.ApiCore.TypeClient.Particulier, saisie, Guid.NewGuid(), new DateOnly(2026, 12, 19));

        Assert.Equal(accepte, !v.Erreurs.ContainsKey(nameof(SaisieClient.NumeroPiece)));
    }
}
