using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Api.Tests.Auth;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Api.Tests.Transactions;
using StarBank.Domain.Entities;
using StarBank.Infrastructure.Persistence;

namespace StarBank.Api.Tests.Guichet;

/// <summary>Suite du lot Guichet : clôture concurrente, rejeu de clé, validations, espèces exécutées, écart figé.</summary>
public class GuichetSuiteTests
{
    private static string Iso(DateTimeOffset d) => Uri.EscapeDataString(d.ToString("o"));

    private static HttpContent Operation(string corps) => UsineApi.Xml($"<OperationGuichet>{corps}</OperationGuichet>");

    // ---------- Clôture concurrente ----------

    /// <summary>Rend la caisse à clôturer entre la lecture et l'enregistrement d'une opération, puis simule le refus xmin.</summary>
    private sealed class CloturePendantOperation(Func<Task> cloture) : SaveChangesInterceptor
    {
        public bool CaisseTouchee { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var entrees = eventData.Context!.ChangeTracker.Entries();
            if (entrees.Any(e => e.Entity is Transaction && e.State == EntityState.Added))
            {
                CaisseTouchee = entrees.Any(e => e.Entity is Caisse && e.State == EntityState.Modified
                    && e.Property(nameof(Caisse.DerniereOperationLe)).IsModified);
                await cloture();
                throw new DbUpdateConcurrencyException("Course simulée : la caisse a été clôturée par ailleurs.");
            }
            return result;
        }
    }

    [Fact]
    public async Task Une_operation_touche_la_caisse_et_echoue_en_409_si_la_cloture_passe_entre_la_lecture_et_l_enregistrement()
    {
        ContexteGuichet? ctx = null;
        var interception = new CloturePendantOperation(() => ctx!.Usine.BaseAsync(async db =>
        {
            var caisse = await db.Caisses.SingleAsync();
            caisse.Cloturer(0m, 0m, ctx.Usine.Horloge.GetUtcNow().UtcDateTime);
            await db.SaveChangesAsync();
            return 0;
        }));
        await using var c = await ContexteGuichet.CreerAsync(1_000_000m, u =>
            u.ServicesSupplementaires = s => s.ConfigureDbContext<StarBankDbContext>(o => o.AddInterceptors(interception)));
        ctx = c;
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Depot", 100_000m);

        Assert.Equal(HttpStatusCode.Conflict, reponse.StatusCode);
        Assert.True(interception.CaisseTouchee, "L'opération doit modifier la ligne de la caisse (jeton xmin).");
        Assert.Equal(0, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
        Assert.Equal(1_000_000m, await c.SoldeAsync());
    }

    // ---------- Rejeu d'une clé avec un autre contenu ----------

    [Theory]
    [InlineData("Depot", "100000", null)]      // montant différent
    [InlineData("Depot", "50000", "Autre motif")] // motif différent
    public async Task Rejouer_une_cle_avec_un_autre_contenu_est_refuse_en_422(string sens, string montant, string? motif)
    {
        await using var c = await ContexteGuichet.CreerAsync(1_000_000m);
        await c.OuvrirEtVerifierAsync();
        var cle = Guid.NewGuid();
        await c.OperationAsync(cle, "Depot", 50_000m);

        var reponse = await c.OperationAsync(cle, sens, decimal.Parse(montant), motif);

        var (statut, code, detail) = await OutilsGuichet.RefusAsync(reponse);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, statut);
        Assert.Equal("CleUtilisee", code);
        Assert.Equal("Cette clé a déjà servi pour une autre opération.", detail);
        Assert.Equal(1_050_000m, await c.SoldeAsync());
    }

    [Fact]
    public async Task Rejouer_une_cle_avec_un_autre_sens_ou_un_autre_compte_est_refuse_en_422()
    {
        await using var c = await ContexteGuichet.CreerAsync(1_000_000m);
        var autre = await c.Usine.AjouterCompteAsync("Awa", "Koffi", 10_000m);
        await c.OuvrirEtVerifierAsync();
        var cle = Guid.NewGuid();
        await c.OperationAsync(cle, "Depot", 50_000m);

        var autreSens = await c.OperationAsync(cle, "Retrait", 50_000m, piece: ContexteGuichet.NumeroPiece);
        var autreCompte = await c.OperationAsync(cle, "Depot", 50_000m, numeroCompte: autre.NumeroCompte);

        Assert.Equal("CleUtilisee", (await OutilsGuichet.RefusAsync(autreSens)).Code);
        Assert.Equal("CleUtilisee", (await OutilsGuichet.RefusAsync(autreCompte)).Code);
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
    }

    [Fact]
    public async Task Rejouer_exactement_la_meme_operation_avec_un_motif_a_blancs_autour_reste_un_rejeu()
    {
        await using var c = await ContexteGuichet.CreerAsync(1_000_000m);
        await c.OuvrirEtVerifierAsync();
        var cle = Guid.NewGuid();
        await c.OperationAsync(cle, "Depot", 50_000m, "Versement du salaire");

        var rejeu = await c.OperationAsync(cle, "Depot", 50_000m, "  Versement du salaire ");

        Assert.Equal(HttpStatusCode.OK, rejeu.StatusCode);
    }

    // ---------- Sens et type de pièce absents ----------

    [Fact]
    public async Task Un_sens_absent_est_refuse_en_400()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.Guichet.PostAsync("api/guichet/operations", Operation(
            $"<Cle>{Guid.NewGuid()}</Cle><NumeroCompte>{c.Compte.NumeroCompte}</NumeroCompte><Montant>10000</Montant>"));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
        Assert.Equal(0, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
    }

    [Fact]
    public async Task Un_type_de_piece_absent_est_refuse_en_400_et_non_pris_pour_une_carte_d_identite()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.Guichet.PostAsync("api/guichet/operations", Operation(
            $"<Cle>{Guid.NewGuid()}</Cle><NumeroCompte>{c.Compte.NumeroCompte}</NumeroCompte><Sens>Retrait</Sens>"
            + $"<Montant>10000</Montant><Piece><Numero>{ContexteGuichet.NumeroPiece}</Numero></Piece>"));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    // ---------- Longueur du numéro de pièce ----------

    [Theory]
    [InlineData("AB-1")]                              // 3 caractères
    [InlineData("a b-1 2")]                           // 4 caractères une fois normalisé
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ12345")]   // 31 caractères
    public async Task Un_numero_de_piece_hors_de_5_a_30_caracteres_apres_normalisation_est_refuse_en_400(string piece)
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Retrait", 10_000m, piece: piece);

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Un_numero_de_5_caracteres_apres_normalisation_passe_la_validation()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Retrait", 10_000m, piece: "ab-12 3");

        // Longueur acceptée ; le numéro n'est simplement pas celui du titulaire.
        Assert.Equal("PieceNonConforme", (await OutilsGuichet.RefusAsync(reponse)).Code);
    }

    // ---------- Espèces exécutées ----------

    [Fact]
    public async Task Les_operations_executees_sont_listees_avec_leurs_totaux_et_sans_les_operations_en_attente()
    {
        await using var c = await ContexteGuichet.CreerAsync(5_000_000m);
        await c.OuvrirEtVerifierAsync();
        await c.OperationAsync(Guid.NewGuid(), "Depot", 100_000m);
        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(5));
        await c.OperationAsync(Guid.NewGuid(), "Retrait", 30_000m, piece: ContexteGuichet.NumeroPiece);
        await c.OperationAsync(Guid.NewGuid(), "Depot", 2_000_000m, OutilsGuichet.MotifLong); // en attente
        var maintenant = c.Usine.Horloge.GetUtcNow();

        var reponse = await c.Comptable.GetAsync($"api/transactions/executees?depuis={Iso(maintenant.AddDays(-1))}&jusqua={Iso(maintenant.AddDays(1))}");

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("OperationsExecutees", xml.Name.LocalName);
        var resume = xml.Element("Resume")!;
        Assert.Equal("1", UsineApi.Valeur(resume, "Depots"));
        Assert.Equal("100000", UsineApi.Valeur(resume, "MontantDepots"));
        Assert.Equal("1", UsineApi.Valeur(resume, "Retraits"));
        Assert.Equal("30000", UsineApi.Valeur(resume, "MontantRetraits"));
        var operations = xml.Element("Elements")!.Elements("Operation").ToList();
        Assert.Equal(2, operations.Count);
        Assert.Equal("Retrait", UsineApi.Valeur(operations[0], "Type")); // la plus récente d'abord
        Assert.Equal("guichet.01", UsineApi.Valeur(operations[0], "SaisiePar"));
        Assert.Equal(c.Compte.NumeroCompte, UsineApi.Valeur(operations[0], "NumeroCompte"));
        Assert.Equal("Élodie Dossou", UsineApi.Valeur(operations[0], "Client"));
        Assert.NotNull(operations[0].Element("Reference"));
        Assert.NotNull(operations[0].Element("SaisieLe"));
    }

    [Fact]
    public async Task Les_operations_executees_respectent_la_periode_demi_ouverte()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();
        await c.OperationAsync(Guid.NewGuid(), "Depot", 100_000m);
        var maintenant = c.Usine.Horloge.GetUtcNow();

        var apres = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync(
            $"api/transactions/executees?depuis={Iso(maintenant.AddHours(1))}&jusqua={Iso(maintenant.AddHours(2))}"));
        var borneIncluse = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync(
            $"api/transactions/executees?depuis={Iso(maintenant)}&jusqua={Iso(maintenant.AddHours(1))}"));
        var borneExclue = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync(
            $"api/transactions/executees?depuis={Iso(maintenant.AddHours(-1))}&jusqua={Iso(maintenant)}"));

        Assert.Empty(apres.Element("Elements")!.Elements());
        Assert.Single(borneIncluse.Element("Elements")!.Elements());
        Assert.Empty(borneExclue.Element("Elements")!.Elements());
    }

    [Theory]
    [InlineData("")]
    [InlineData("?depuis=2026-12-01T00:00:00Z")]
    [InlineData("?depuis=2026-12-02T00:00:00Z&jusqua=2026-12-01T00:00:00Z")]
    [InlineData("?depuis=2026-10-01T00:00:00Z&jusqua=2026-12-01T00:00:00Z")]
    public async Task Les_operations_executees_exigent_une_periode_valide_de_31_jours_au_plus(string requete)
    {
        await using var c = await ContexteGuichet.CreerAsync();

        var reponse = await c.Comptable.GetAsync("api/transactions/executees" + requete);

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Les_operations_executees_sont_reservees_a_la_validation()
    {
        await using var c = await ContexteGuichet.CreerAsync();

        var reponse = await c.Guichet.GetAsync("api/transactions/executees?depuis=2026-12-01T00:00:00Z&jusqua=2026-12-02T00:00:00Z");

        Assert.Equal(HttpStatusCode.Forbidden, reponse.StatusCode);
    }

    // ---------- Écart figé à la clôture ----------

    [Fact]
    public async Task L_ecart_est_fige_a_la_cloture_et_une_decision_posterieure_ne_le_fait_pas_bouger()
    {
        await using var c = await ContexteGuichet.CreerAsync(10_000_000m);
        await c.OuvrirEtVerifierAsync(5_000_000m);

        var avant = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse"));
        Assert.Null(avant.Element("EspecesAttenduesCloture"));

        await c.OperationAsync(Guid.NewGuid(), "Depot", 100_000m);
        await c.OperationAsync(Guid.NewGuid(), "Retrait", 50_000m, piece: ContexteGuichet.NumeroPiece);
        await c.OperationAsync(Guid.NewGuid(), "Depot", 1_500_000m, OutilsGuichet.MotifLong); // en attente : espèces reçues
        await c.OperationAsync(Guid.NewGuid(), "Retrait", 1_200_000m, OutilsGuichet.MotifLong, ContexteGuichet.NumeroPiece); // en attente : non payé
        // 5 000 000 + 100 000 - 50 000 + 1 500 000 = 6 550 000

        var cloture = await UsineApi.LireXmlAsync(await c.Guichet.PostAsync("api/guichet/caisse/cloturer",
            UsineApi.Xml("<ClotureCaisse><EspecesComptees>6500000</EspecesComptees></ClotureCaisse>")));
        Assert.Equal("6550000", UsineApi.Valeur(cloture, "EspecesAttenduesCloture"));
        Assert.Equal(6_550_000m, await c.Usine.BaseAsync(async db => (await db.Caisses.SingleAsync()).EspecesAttenduesCloture!.Value));

        // La comptabilité rejette le dépôt en attente après la clôture : l'écart reste celui de la clôture.
        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(2));
        var attente = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync("api/transactions/en-attente"));
        var depot = attente.Elements().Single(e => UsineApi.Valeur(e, "Type") == "Depot");
        await c.Comptable.PostAsync($"api/transactions/{UsineApi.Valeur(depot, "Id")}/rejeter",
            UsineApi.Xml("<Rejet><Motif>Origine des fonds non justifiée au dossier.</Motif></Rejet>"));

        var apres = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse"));
        Assert.Equal("6550000", UsineApi.Valeur(apres, "EspecesAttenduesCloture"));
        var operations = apres.Element("Operations")!.Elements().ToList();
        var rejetee = operations.Single(o => UsineApi.Valeur(o, "Statut") == "Rejetee");
        var clotureeLe = DateTime.Parse(UsineApi.Valeur(apres, "ClotureeLe")!, null, System.Globalization.DateTimeStyles.RoundtripKind);
        Assert.True(DateTime.Parse(UsineApi.Valeur(rejetee, "DecideLe")!, null, System.Globalization.DateTimeStyles.RoundtripKind) > clotureeLe);
        Assert.All(operations.Where(o => UsineApi.Valeur(o, "Statut") is "Executee" or "EnAttente"), o => Assert.Null(o.Element("DecideLe")));
    }

    // ---------- Opérations réglées un autre jour ----------

    /// <summary>Un jour plus tard, chacun se reconnecte : les sessions de la veille ont expiré.</summary>
    private static async Task LendemainAsync(ContexteGuichet c, bool comptable = true)
    {
        c.Usine.Horloge.Avancer(TimeSpan.FromDays(1));
        foreach (var (client, login) in new[] { (c.Guichet, "guichet.01"), (c.Comptable, "compta.01") })
            if (comptable || client == c.Guichet) client.DefaultRequestHeaders.Authorization = new("Bearer", await ConnexionTests.JetonAsync(c.Usine, login));
    }

    private static async Task DeciderAsync(ContexteGuichet c, string type, bool valider)
    {
        var attente = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync("api/transactions/en-attente"));
        var id = UsineApi.Valeur(attente.Elements().Single(e => UsineApi.Valeur(e, "Type") == type), "Id");
        var reponse = valider
            ? await c.Comptable.PostAsync($"api/transactions/{id}/valider", null)
            : await c.Comptable.PostAsync($"api/transactions/{id}/rejeter", UsineApi.Xml("<Rejet><Motif>Origine des fonds non justifiée au dossier.</Motif></Rejet>"));
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
    }

    /// <summary>PostgreSQL rend « 6500000.00 » là où la base en mémoire rend « 6500000 ».</summary>
    private static decimal Nombre(string? valeur) => decimal.Parse(valeur!, System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<decimal> AttenduesAsync(ContexteGuichet c, string requete = "") =>
        Nombre(UsineApi.Valeur(await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse" + requete)), "EspecesAttendues"));

    private static async Task<decimal> CloturerAsync(ContexteGuichet c, string? jour = null) =>
        Nombre(UsineApi.Valeur(await UsineApi.LireXmlAsync(await c.Guichet.PostAsync("api/guichet/caisse/cloturer", UsineApi.Xml(
            "<ClotureCaisse><EspecesComptees>1000000</EspecesComptees>"
            + (jour is null ? "" : $"<Jour>{jour}</Jour><Motif>Départ précipité, caisse oubliée ce soir-là.</Motif>") + "</ClotureCaisse>"))),
            "EspecesAttenduesCloture"));

    [Fact]
    public Task Une_operation_reglee_le_lendemain_sort_de_la_caisse_du_lendemain_seulement() => ReglementLeLendemainAsync(null);

    [FactPostgres]
    public async Task Une_operation_reglee_le_lendemain_sort_de_la_bonne_caisse_sur_postgresql() =>
        await ReglementLeLendemainAsync(await UsinePostgres.CreerAsync());

    private static async Task ReglementLeLendemainAsync(UsineApi? usine)
    {
        await using var c = await ContexteGuichet.CreerAsync(10_000_000m, base_: usine);
        await c.OuvrirEtVerifierAsync(5_000_000m);
        await c.OperationAsync(Guid.NewGuid(), "Retrait", 1_200_000m, OutilsGuichet.MotifLong, ContexteGuichet.NumeroPiece);
        await c.OperationAsync(Guid.NewGuid(), "Depot", 1_500_000m, OutilsGuichet.MotifLong);
        Assert.Equal(6500000m, await CloturerAsync(c)); // dépôt reçu, retrait pas encore payé

        // Le retrait est validé le soir même après la clôture, le dépôt rejeté le lendemain : les deux se règlent le lendemain.
        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(2));
        await DeciderAsync(c, "Retrait", valider: true);
        await LendemainAsync(c);
        await c.OuvrirEtVerifierAsync(5_000_000m);
        Assert.Equal(3800000m, await AttenduesAsync(c));
        await DeciderAsync(c, "Depot", valider: false);
        Assert.Equal(2300000m, await AttenduesAsync(c));
        var caisse = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse"));
        Assert.Equal(2, caisse.Element("Reglements")!.Elements().Count());
        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(2));
        Assert.Equal(2300000m, await CloturerAsync(c));

        // Déjà réglées : elles ne comptent plus le surlendemain.
        await LendemainAsync(c, comptable: false); // 10 essais de connexion par minute au plus
        await c.OuvrirEtVerifierAsync(5_000_000m);
        Assert.Equal(5000000m, await AttenduesAsync(c));
    }

    [Fact]
    public async Task Une_caisse_cloturee_en_retard_ignore_les_decisions_prises_apres_son_jour()
    {
        await using var c = await ContexteGuichet.CreerAsync(10_000_000m);
        await c.OuvrirEtVerifierAsync(5_000_000m);
        var jour = UsineApi.Valeur(await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse")), "Jour")!;
        await c.OperationAsync(Guid.NewGuid(), "Retrait", 1_200_000m, OutilsGuichet.MotifLong, ContexteGuichet.NumeroPiece);

        await LendemainAsync(c);
        await DeciderAsync(c, "Retrait", valider: true);
        Assert.Equal(5000000m, await AttenduesAsync(c, "?jour=" + jour));
        Assert.Equal(5000000m, await CloturerAsync(c, jour));

        await c.OuvrirEtVerifierAsync(5_000_000m);
        Assert.Equal(3800000m, await AttenduesAsync(c));
    }

    [Fact]
    public async Task Une_operation_validee_le_jour_meme_ne_compte_qu_une_fois()
    {
        await using var c = await ContexteGuichet.CreerAsync(10_000_000m);
        await c.OuvrirEtVerifierAsync(5_000_000m);
        await c.OperationAsync(Guid.NewGuid(), "Retrait", 1_200_000m, OutilsGuichet.MotifLong, ContexteGuichet.NumeroPiece);
        await DeciderAsync(c, "Retrait", valider: true);
        Assert.Equal(3800000m, await AttenduesAsync(c));
        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(2));
        Assert.Equal(3800000m, await CloturerAsync(c));

        await LendemainAsync(c);
        await c.OuvrirEtVerifierAsync(5_000_000m);
        Assert.Equal(5000000m, await AttenduesAsync(c));
    }
}
