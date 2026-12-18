using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Guichet.ApiCore;

/// <summary>
/// Douze comptes de démonstration et, pour guichet.01, huit opérations déjà saisies aujourd'hui (toujours les mêmes).
/// Les opérations enregistrées et les soldes sont gardés en mémoire tant que l'application tourne.
/// ApiCore:Demo:EtatClients = « erreur » simule une panne ; « vide » : aucune opération déjà saisie.
/// </summary>
public sealed class FakeGuichetApi : IGuichetApi
{
    public const string GuichetierDemo = "guichet.01";
    public const decimal FondsOuvertureDemo = 5_000_000m;

    private sealed record ModeleCompte(string Numero, string Titulaire, TypeCompteGuichet Type, decimal Solde, StatutCompteGuichet Statut, TypePiece Piece, string Fin);

    private static readonly ModeleCompte[] Comptes =
    [
        new("CPT-0091", "Akpédjé Houénou", TypeCompteGuichet.Courant, 1_245_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "4521"),
        new("CPT-0092", "Akpédjé Houénou", TypeCompteGuichet.Epargne, 3_480_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "4521"),
        new("CPT-0133", "Rachida Bello", TypeCompteGuichet.Courant, 312_500m, StatutCompteGuichet.Actif, TypePiece.Passeport, "7730"),
        new("CPT-0102", "Sèna Agossou", TypeCompteGuichet.Courant, 86_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "1188"),
        new("CPT-0088", "Pharmacie du Port SARL", TypeCompteGuichet.Professionnel, 18_750_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "6402"),
        new("CPT-0141", "Fifamè Kiki", TypeCompteGuichet.Epargne, 540_000m, StatutCompteGuichet.Actif, TypePiece.CarteConsulaire, "0915"),
        new("CPT-0059", "Coopérative Agricole de Bohicon", TypeCompteGuichet.Professionnel, 7_920_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "3357"),
        new("CPT-0097", "Théodore Ahouandjinou", TypeCompteGuichet.Courant, 2_150_000m, StatutCompteGuichet.Actif, TypePiece.Passeport, "2046"),
        new("CPT-0115", "Nadège Sossa", TypeCompteGuichet.Courant, 45_000m, StatutCompteGuichet.Bloque, TypePiece.CarteIdentite, "8814"),
        new("CPT-0126", "Koffi Dossou", TypeCompteGuichet.Courant, 640_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "5570"),
        new("CPT-0127", "Ghislain Zinsou", TypeCompteGuichet.Courant, 4_300_000m, StatutCompteGuichet.Actif, TypePiece.Passeport, "6129"),
        new("CPT-0118", "Mireille Tossou", TypeCompteGuichet.Courant, 210_000m, StatutCompteGuichet.Actif, TypePiece.CarteIdentite, "9903"),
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
    private readonly ConcurrentDictionary<string, List<OperationGuichet>> _saisies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Guid, ResultatOperation> _deja = new();
    private int _prochain = 24108;

    public FakeGuichetApi(IOptions<DemoOptions> demo, TimeProvider horloge)
    {
        _demo = demo;
        _horloge = horloge;
        _soldes = Comptes.ToDictionary(c => c.Numero, c => c.Solde, StringComparer.OrdinalIgnoreCase);
    }

    private string? Etat => _demo.Value.EtatClients?.Trim().ToLowerInvariant();

    private void SimulerPanne()
    {
        if (Etat == "erreur")
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
    }

    private CompteGuichet Compte(ModeleCompte m)
    {
        lock (_verrou) return new CompteGuichet(m.Numero, m.Titulaire, m.Type, _soldes[m.Numero], m.Statut, new PieceEnregistree(m.Piece, m.Fin));
    }

    private static ModeleCompte? Trouver(string? numero) =>
        Comptes.FirstOrDefault(c => string.Equals(c.Numero, numero?.Trim(), StringComparison.OrdinalIgnoreCase));

    private List<OperationGuichet> Saisies(string login) => _saisies.GetOrAdd(login, l =>
    {
        if (!string.Equals(l, GuichetierDemo, StringComparison.OrdinalIgnoreCase) || Etat == "vide") return [];
        var jour = Format.EnAgence(_horloge.GetUtcNow());
        return Journee.Select(o => new OperationGuichet("GUI-" + o.N, o.Compte, Trouver(o.Compte)!.Titulaire, o.Sens, o.Montant, o.Statut,
            new DateTimeOffset(jour.Year, jour.Month, jour.Day, o.Heure, o.Minute, 0, jour.Offset), o.Motif, o.MotifRejet)).ToList();
    });

    public Task<CaisseDuJour> LireCaisseAsync(Guichetier guichetier, CancellationToken ct)
    {
        SimulerPanne();
        var jour = DateOnly.FromDateTime(Format.EnAgence(_horloge.GetUtcNow()).DateTime);
        var saisies = Saisies(guichetier.Login);
        List<OperationGuichet> liste;
        lock (_verrou)
            liste = saisies.Where(o => DateOnly.FromDateTime(Format.EnAgence(o.SaisieLe).DateTime) == jour)
                .OrderByDescending(o => o.SaisieLe).ThenByDescending(o => o.Reference, StringComparer.Ordinal).ToList();
        return Task.FromResult(new CaisseDuJour(jour, FondsOuvertureDemo, liste));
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
        var modele = Trouver(d.Compte);
        if (modele is null) return Task.FromResult(new ResultatOperation(IssueOperation.Introuvable));
        var saisies = Saisies(guichetier.Login);

        lock (_verrou)
        {
            if (_deja.TryGetValue(d.Cle, out var deja)) return Task.FromResult(deja);

            ResultatOperation Refus(string raison) => new(IssueOperation.Refusee, Refus: raison);
            var solde = _soldes[modele.Numero];
            ResultatOperation resultat;
            if (modele.Statut == StatutCompteGuichet.Bloque)
                resultat = Refus($"Le compte {modele.Numero} est bloqué : aucune opération au guichet.");
            else if (d.Montant < ReglesGuichet.MontantMinimum || d.Montant > ReglesGuichet.MontantMaximum)
                resultat = Refus("Montant hors des limites du guichet.");
            else if (d.Montant > ReglesGuichet.SeuilValidation && (d.Motif?.Length ?? 0) < ReglesGuichet.MotifMin)
                resultat = Refus("Au-delà du seuil de validation, un motif est obligatoire.");
            else if (d.Sens == SensGuichet.Retrait && (d.Piece is null || d.Piece.Type != modele.Piece
                     || !d.Piece.Numero.Trim().EndsWith(modele.Fin, StringComparison.OrdinalIgnoreCase)))
                resultat = Refus("La pièce présentée ne correspond pas à celle du titulaire : retrait refusé.");
            else if (d.Sens == SensGuichet.Retrait && d.Montant > Disponible(modele.Numero, solde))
                resultat = Refus($"Solde disponible insuffisant sur {modele.Numero} ({Format.Francs(Disponible(modele.Numero, solde))}, retraits en attente déduits).");
            else
            {
                var enAttente = d.Montant > ReglesGuichet.SeuilValidation;
                var reference = "GUI-" + (++_prochain).ToString(CultureInfo.InvariantCulture);
                if (!enAttente) _soldes[modele.Numero] = solde + (d.Sens == SensGuichet.Depot ? d.Montant : -d.Montant);
                saisies.Add(new OperationGuichet(reference, modele.Numero, modele.Titulaire, d.Sens, d.Montant,
                    enAttente ? StatutOperationGuichet.EnAttente : StatutOperationGuichet.Executee, _horloge.GetUtcNow(), d.Motif));
                resultat = new ResultatOperation(enAttente ? IssueOperation.EnAttente : IssueOperation.Executee, reference, _soldes[modele.Numero]);
            }
            _deja[d.Cle] = resultat;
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
