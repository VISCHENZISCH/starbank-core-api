using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Guichet.ApiCore;

/// <summary>
/// Douze comptes de démonstration. Mêmes règles que l'API : caisse à ouvrir avant toute opération, une seule ouverture par jour,
/// clôture avec espèces comptées, pièce facultative (sans pièce enregistrée, pas de retrait), clé d'idempotence propre à un employé.
/// guichet.01 trouve sa caisse déjà ouverte (fonds de 5 000 000 F) avec huit opérations saisies aujourd'hui (toujours les mêmes) ;
/// les autres guichetiers, et guichet.01 en mode « vide », doivent ouvrir leur caisse.
/// Opérations, caisses et soldes sont gardés en mémoire tant que l'application tourne.
/// ApiCore:Demo:EtatClients = « erreur » simule une panne ; « vide » : caisse non ouverte, aucune opération déjà saisie ;
/// « ancienne » : de même, et la caisse de la veille (fonds de 2 000 000 F) n'a pas été clôturée.
/// </summary>
public sealed class FakeGuichetApi : IGuichetApi
{
    public const string GuichetierDemo = "guichet.01";
    public const decimal FondsOuvertureDemo = 5_000_000m;

    private sealed record ModeleCompte(string Numero, string Titulaire, TypeCompteGuichet Type, decimal Solde, StatutCompteGuichet Statut, TypePiece? Piece, string? Fin, decimal? DepotAttendu = null);

    private static readonly ModeleCompte[] Comptes =
    [
        new("CPT-0091", "Akpédjé Houénou", TypeCompteGuichet.Courant, 1_245_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "4521"),
        new("CPT-0092", "Akpédjé Houénou", TypeCompteGuichet.Epargne, 3_480_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "4521"),
        new("CPT-0133", "Rachida Bello", TypeCompteGuichet.Courant, 312_500m, StatutCompteGuichet.Actif, TypePiece.Passeport, "7730"),
        new("CPT-0102", "Sèna Agossou", TypeCompteGuichet.Courant, 86_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "1188"),
        new("CPT-0088", "Pharmacie du Port SARL", TypeCompteGuichet.Professionnel, 18_750_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "6402"),
        new("CPT-0141", "Fifamè Kiki", TypeCompteGuichet.Epargne, 540_000m, StatutCompteGuichet.Actif, TypePiece.CarteConsulaire, "0915"),
        new("CPT-0059", "Coopérative Agricole de Bohicon", TypeCompteGuichet.Professionnel, 7_920_000m, StatutCompteGuichet.Actif, null, null),
        new("CPT-0097", "Théodore Ahouandjinou", TypeCompteGuichet.Courant, 2_150_000m, StatutCompteGuichet.Actif, TypePiece.Passeport, "2046"),
        new("CPT-0115", "Nadège Sossa", TypeCompteGuichet.Courant, 45_000m, StatutCompteGuichet.Bloque, TypePiece.CarteIdentite, "8814"),
        new("CPT-0126", "Koffi Dossou", TypeCompteGuichet.Courant, 640_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "5570"),
        new("CPT-0127", "Ghislain Zinsou", TypeCompteGuichet.Courant, 4_300_000m, StatutCompteGuichet.Actif, TypePiece.Passeport, "6129"),
        new("CPT-0118", "Mireille Tossou", TypeCompteGuichet.Courant, 210_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "9903"),
        new("CPT-0150", "Amavi Kpossou", TypeCompteGuichet.Courant, 0m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "3307", 150_000m),
    ];

    private sealed record ModeleOperation(int N, string Compte, SensGuichet Sens, decimal Montant, StatutOperationGuichet Statut, int Heure, int Minute, string? Motif, string? MotifRejet = null);

    /// <summary>Opérations déjà saisies par guichet.01 aujourd'hui (les soldes ci-dessus en tiennent déjà compte).</summary>
    private static readonly ModeleOperation[] Journee =
    [
        new(24101, "CPT-0133", SensGuichet.Depot, 150_000m, StatutOperationGuichet.Executee, 8, 5, null),
        new(24102, "CPT-0097", SensGuichet.Retrait, 200_000m, StatutOperationGuichet.Executee, 8, 22, null),
        new(24103, "CPT-0088", SensGuichet.Depot, 2_350_000m, StatutOperationGuichet.EnAttente, 8, 47,
            "Recette hebdomadaire de la pharmacie, bordereau de versement n° 1187 signé par le gérant."),
        new(24104, "CPT-0118", SensGuichet.Retrait, 95_000m, StatutOperationGuichet.Executee, 9, 12, null),
        new(24105, "CPT-0141", SensGuichet.Depot, 50_000m, StatutOperationGuichet.Executee, 9, 40, "Épargne mensuelle"),
        new(24106, "CPT-0059", SensGuichet.Retrait, 1_800_000m, StatutOperationGuichet.Validee, 10, 15,
            "Paie des membres de la coopérative, procuration du président présentée."),
        new(24107, "CPT-0102", SensGuichet.Depot, 25_000m, StatutOperationGuichet.Executee, 10, 52, null),
        new(24108, "CPT-0126", SensGuichet.Retrait, 1_250_000m, StatutOperationGuichet.Rejetee, 11, 30,
            "Achat de matériel agricole, devis du fournisseur présenté par le client.",
            "Signature différente du spécimen enregistré, client à recontacter."),
    ];

    private readonly IOptions<DemoOptions> _demo;
    private readonly TimeProvider _horloge;
    private readonly object _verrou = new();
    private readonly Dictionary<string, decimal> _soldes;
    private readonly Dictionary<string, decimal> _attentes;
    private readonly ConcurrentDictionary<string, List<OperationGuichet>> _saisies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Guid, (string Login, ResultatOperation Resultat)> _deja = new();
    private readonly Dictionary<(string Login, DateOnly Jour), EtatCaisse> _caisses = new();
    private int _prochain = 24108;

    private sealed class EtatCaisse
    {
        public decimal Fonds { get; init; }
        public DateTimeOffset OuverteLe { get; init; }
        public DateTimeOffset? ClotureeLe { get; set; }
        public decimal? Comptees { get; set; }
        public decimal? Attendues { get; set; }
    }

    public FakeGuichetApi(IOptions<DemoOptions> demo, TimeProvider horloge)
    {
        _demo = demo;
        _horloge = horloge;
        _soldes = Comptes.ToDictionary(c => c.Numero, c => c.Solde, StringComparer.OrdinalIgnoreCase);
        _attentes = Comptes.Where(c => c.DepotAttendu is not null).ToDictionary(c => c.Numero, c => c.DepotAttendu!.Value, StringComparer.OrdinalIgnoreCase);
    }

    private string? Etat => _demo.Value.EtatClients?.Trim().ToLowerInvariant();

    private void SimulerPanne()
    {
        if (Etat == "erreur")
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
    }

    private CompteGuichet Compte(ModeleCompte m)
    {
        lock (_verrou) return new CompteGuichet(m.Numero, m.Titulaire, m.Type, _soldes[m.Numero], m.Statut,
            m.Piece is { } p && m.Fin is { } fin ? new PieceEnregistree(p, fin) : null,
            _attentes.TryGetValue(m.Numero, out var attendu) ? attendu : null);
    }

    private static ModeleCompte? Trouver(string? numero) =>
        Comptes.FirstOrDefault(c => string.Equals(c.Numero, numero?.Trim(), StringComparison.OrdinalIgnoreCase));

    private List<OperationGuichet> Saisies(string login) => _saisies.GetOrAdd(login, l =>
    {
        if (!string.Equals(l, GuichetierDemo, StringComparison.OrdinalIgnoreCase) || Etat is "vide" or "ancienne") return [];
        var jour = Format.EnAgence(_horloge.GetUtcNow());
        return Journee.Select(o => new OperationGuichet("GUI-" + o.N, o.Compte, Trouver(o.Compte)!.Titulaire, o.Sens, o.Montant, o.Statut,
            new DateTimeOffset(jour.Year, jour.Month, jour.Day, o.Heure, o.Minute, 0, jour.Offset), o.Motif, o.MotifRejet,
            o.Statut is StatutOperationGuichet.Validee or StatutOperationGuichet.Rejetee
                ? new DateTimeOffset(jour.Year, jour.Month, jour.Day, o.Heure, o.Minute, 0, jour.Offset).AddMinutes(20)
                : null)).ToList();
    });

    private DateOnly Aujourdhui() => DateOnly.FromDateTime(Format.EnAgence(_horloge.GetUtcNow()).DateTime);

    /// <summary>Caisse du jour de ce guichetier ; celle de guichet.01 existe déjà (démonstration), sauf en mode « vide ». Appelé sous <see cref="_verrou"/>.</summary>
    private EtatCaisse? CaisseDe(string login, DateOnly jour)
    {
        if (_caisses.TryGetValue((login, jour), out var etat)) return etat;
        if (!string.Equals(login, GuichetierDemo, StringComparison.OrdinalIgnoreCase) || Etat == "vide") return null;
        if (Etat == "ancienne")
            return jour != Aujourdhui().AddDays(-1) ? null : _caisses[(login, jour)] = new EtatCaisse
            {
                Fonds = 2_000_000m, OuverteLe = new DateTimeOffset(jour.Year, jour.Month, jour.Day, 7, 45, 0, Format.HeureAgence)
            };
        if (jour != Aujourdhui()) return null;
        var ouverte = new DateTimeOffset(jour.Year, jour.Month, jour.Day, 7, 45, 0, Format.HeureAgence);
        return _caisses[(login, jour)] = new EtatCaisse { Fonds = FondsOuvertureDemo, OuverteLe = ouverte };
    }

    /// <summary>Appelé sous <see cref="_verrou"/> ; les opérations ne sont lues que par la caisse du jour.</summary>
    private CaisseDuJour Construire(string login, DateOnly jour, IReadOnlyList<OperationGuichet> operations)
    {
        var etat = CaisseDe(login, jour);
        if (etat is null) return new CaisseDuJour(jour, StatutCaisse.NonOuverte, 0m, operations, AncienneOuverte: AncienneOuverte(login));
        return new CaisseDuJour(jour, etat.ClotureeLe is null ? StatutCaisse.Ouverte : StatutCaisse.Cloturee, etat.Fonds, operations,
            etat.OuverteLe, etat.ClotureeLe, etat.Comptees, etat.Attendues, AncienneOuverte(login));
    }

    /// <summary>Appelé sous <see cref="_verrou"/>.</summary>
    private DateOnly? AncienneOuverte(string login)
    {
        var jour = Aujourdhui();
        CaisseDe(login, jour.AddDays(-1)); // crée celle de la veille en mode « ancienne »
        return _caisses.Where(c => string.Equals(c.Key.Login, login, StringComparison.OrdinalIgnoreCase) && c.Key.Jour < jour && c.Value.ClotureeLe is null)
            .Select(c => (DateOnly?)c.Key.Jour).Min();
    }

    private CaisseDuJour Lire(string login, DateOnly? demande = null)
    {
        var jour = demande ?? Aujourdhui();
        var saisies = Saisies(login);
        lock (_verrou)
        {
            var liste = saisies.Where(o => DateOnly.FromDateTime(Format.EnAgence(o.SaisieLe).DateTime) == jour)
                .OrderByDescending(o => o.SaisieLe).ThenByDescending(o => o.Reference, StringComparer.Ordinal).ToList();
            return Construire(login, jour, liste);
        }
    }

    public Task<CaisseDuJour> LireCaisseAsync(Guichetier guichetier, CancellationToken ct)
    {
        SimulerPanne();
        return Task.FromResult(Lire(guichetier.Login));
    }

    public Task<CaisseDuJour> LireAncienneCaisseAsync(Guichetier guichetier, DateOnly jour, CancellationToken ct)
    {
        SimulerPanne();
        return Task.FromResult(Lire(guichetier.Login, jour));
    }

    public Task<ResultatCaisse> OuvrirCaisseAsync(Guichetier guichetier, decimal fonds, CancellationToken ct)
    {
        SimulerPanne();
        var jour = Aujourdhui();
        lock (_verrou)
        {
            if (fonds < 0 || fonds > ReglesGuichet.FondsMaximum)
                return Task.FromResult(new ResultatCaisse(null, $"Le fonds d'ouverture doit être compris entre 0 F et {Format.Francs(ReglesGuichet.FondsMaximum)}."));
            if (CaisseDe(guichetier.Login, jour) is not null)
                return Task.FromResult(new ResultatCaisse(null, "Une caisse a déjà été ouverte aujourd'hui : elle ne peut pas être rouverte le même jour."));
            if (AncienneOuverte(guichetier.Login) is { } ancienne)
                return Task.FromResult(new ResultatCaisse(null, $"Votre caisse du {ancienne.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} n'a pas été clôturée : clôturez-la avant d'en ouvrir une nouvelle."));
            _caisses[(guichetier.Login, jour)] = new EtatCaisse { Fonds = fonds, OuverteLe = _horloge.GetUtcNow() };
        }
        return Task.FromResult(new ResultatCaisse(Lire(guichetier.Login)));
    }

    public Task<ResultatCaisse> CloturerCaisseAsync(Guichetier guichetier, decimal especesComptees, CancellationToken ct) =>
        CloturerAsync(guichetier, Aujourdhui(), especesComptees);

    public Task<ResultatCaisse> CloturerAncienneCaisseAsync(Guichetier guichetier, DateOnly jour, decimal especesComptees, string motif, CancellationToken ct) =>
        CloturerAsync(guichetier, jour, especesComptees);

    private Task<ResultatCaisse> CloturerAsync(Guichetier guichetier, DateOnly jour, decimal especesComptees)
    {
        SimulerPanne();
        lock (_verrou)
        {
            var etat = CaisseDe(guichetier.Login, jour);
            if (etat is null)
                return Task.FromResult(new ResultatCaisse(null, "Aucune caisse n'est ouverte aujourd'hui : il n'y a rien à clôturer."));
            if (etat.ClotureeLe is not null)
                return Task.FromResult(new ResultatCaisse(null, "La caisse d'aujourd'hui est déjà clôturée."));
            if (especesComptees < 0)
                return Task.FromResult(new ResultatCaisse(null, "Les espèces comptées ne peuvent pas être négatives."));
            // Comme l'API : l'écart est figé à la clôture, même formule que la vue de la caisse.
            var jourOps = Saisies(guichetier.Login)
                .Where(o => DateOnly.FromDateTime(Format.EnAgence(o.SaisieLe).DateTime) == jour).ToList();
            etat.Attendues = Operations.VueCaisse.CalculerEspecesAttendues(etat.Fonds, jourOps);
            etat.ClotureeLe = _horloge.GetUtcNow();
            etat.Comptees = especesComptees;
        }
        return Task.FromResult(new ResultatCaisse(Lire(guichetier.Login, jour)));
    }

    public Task<IReadOnlyList<CompteGuichet>> RechercherComptesAsync(Guichetier guichetier, string? texte, CancellationToken ct)
    {
        SimulerPanne();
        var t = texte?.Trim();
        IReadOnlyList<CompteGuichet> liste = Comptes
            .Where(c => string.IsNullOrEmpty(t) || Contient(c.Numero, t) || Contient(c.Titulaire, t))
            .Select(Compte)
            .ToList();
        return Task.FromResult(liste);
    }

    public Task<CompteGuichet?> LireCompteAsync(Guichetier guichetier, string numero, CancellationToken ct)
    {
        SimulerPanne();
        return Task.FromResult(Trouver(numero) is { } m ? Compte(m) : null);
    }

    public Task<ResultatOperation> EnregistrerAsync(Guichetier guichetier, DemandeOperation d, CancellationToken ct)
    {
        SimulerPanne();
        var saisies = Saisies(guichetier.Login);
        var jour = Aujourdhui();

        lock (_verrou)
        {
            ResultatOperation Refus(string raison) => new(IssueOperation.Refusee, Refus: raison);

            // 1. Clé déjà vue : même résultat, sauf si elle appartient à un autre employé.
            if (_deja.TryGetValue(d.Cle, out var deja))
                return Task.FromResult(string.Equals(deja.Login, guichetier.Login, StringComparison.OrdinalIgnoreCase)
                    ? deja.Resultat
                    : Refus("Cette clé d'opération a déjà servi pour un autre employé."));

            // 2. Caisse ouverte et non clôturée.
            if (CaisseDe(guichetier.Login, jour) is not { ClotureeLe: null })
                return Task.FromResult(new ResultatOperation(IssueOperation.CaisseFermee,
                    Refus: "Aucune caisse ouverte : ouvrez la caisse avant toute opération."));

            ResultatOperation resultat;
            if (d.Montant < ReglesGuichet.MontantMinimum || d.Montant > ReglesGuichet.MontantMaximum)
                resultat = Refus("Montant hors des limites du guichet.");
            else if (d.Montant > ReglesGuichet.SeuilValidation && (d.Motif?.Length ?? 0) < ReglesGuichet.MotifMin)
                resultat = Refus("Au-delà du seuil de validation, un motif est obligatoire.");
            else if (Trouver(d.Compte) is not { } modele)
                return Task.FromResult(new ResultatOperation(IssueOperation.Introuvable));
            else
            {
                var solde = _soldes[modele.Numero];
                if (modele.Statut == StatutCompteGuichet.Bloque)
                    resultat = Refus($"Le compte {modele.Numero} est bloqué : aucune opération au guichet.");
                else if (d.Sens == SensGuichet.Retrait && (d.Piece is null || modele.Piece is null || d.Piece.Type != modele.Piece
                         || !d.Piece.Numero.Trim().EndsWith(modele.Fin!, StringComparison.OrdinalIgnoreCase)))
                    resultat = Refus("Pièce non conforme ou non enregistrée : retrait refusé.");
                else if (d.Sens == SensGuichet.Retrait && d.Montant > Disponible(modele.Numero, solde))
                    resultat = Refus($"Solde disponible insuffisant sur {modele.Numero} ({Format.Francs(Disponible(modele.Numero, solde))}, retraits en attente déduits).");
                else
                {
                    var enAttente = d.Montant > ReglesGuichet.SeuilValidation;
                    var reference = "GUI-" + (++_prochain).ToString(CultureInfo.InvariantCulture);
                    if (!enAttente) _soldes[modele.Numero] = solde + (d.Sens == SensGuichet.Depot ? d.Montant : -d.Montant);
                    if (!enAttente && d.Sens == SensGuichet.Depot) _attentes.Remove(modele.Numero); // le dépôt exécuté efface l'attente
                    saisies.Add(new OperationGuichet(reference, modele.Numero, modele.Titulaire, d.Sens, d.Montant,
                        enAttente ? StatutOperationGuichet.EnAttente : StatutOperationGuichet.Executee, _horloge.GetUtcNow(), d.Motif));
                    resultat = new ResultatOperation(enAttente ? IssueOperation.EnAttente : IssueOperation.Executee, reference, _soldes[modele.Numero]);
                }
            }
            // Comme l'API : seule une opération enregistrée est rejouable ; un refus peut être resaisi avec la même clé.
            if (resultat.Issue is IssueOperation.Executee or IssueOperation.EnAttente) _deja[d.Cle] = (guichetier.Login, resultat);
            return Task.FromResult(resultat);
        }
    }

    /// <summary>
    /// Solde moins les retraits en attente de validation sur ce compte (tous guichetiers confondus) :
    /// deux retraits au-delà du seuil ne peuvent pas, à eux deux, dépasser le solde. Appelé sous <see cref="_verrou"/>.
    /// </summary>
    private decimal Disponible(string compte, decimal solde) => solde - _saisies.Values.SelectMany(s => s)
        .Where(o => o.Sens == SensGuichet.Retrait && o.Statut == StatutOperationGuichet.EnAttente
                    && string.Equals(o.Compte, compte, StringComparison.OrdinalIgnoreCase))
        .Sum(o => o.Montant);

    private static bool Contient(string source, string texte) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(source, texte, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}
