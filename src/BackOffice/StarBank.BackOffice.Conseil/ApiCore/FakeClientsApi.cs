using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Conseil.ApiCore;

/// <summary>
/// Portefeuille de démonstration de 248 clients : 8 clients écrits à la main en tête
/// (dates recalées sur aujourd'hui), puis 240 clients générés de façon déterministe, avec des totaux
/// cohérents avec les chiffres clés (encours 412,8 M FCFA, 191 accès actifs).
/// ApiCore:Demo:EtatClients = « erreur » simule une panne de l'API.
/// Fiches : celle d'Akpédjé Houénou est écrite à la main, les autres sont générées à partir du numéro.
/// Les gels d'accès et le journal des fiches sont gardés en mémoire tant que l'application tourne.
/// </summary>
public sealed class FakeClientsApi(IOptions<DemoOptions> demo, TimeProvider horloge) : IClientsApi
{
    public const int NombreClients = 248;
    public const decimal EncoursTotal = 412_800_000m;
    public const int AccesActifs = 191;
    /// <summary>Demandes d'accès en ligne au démarrage (voir <see cref="DemandesDemo"/>).</summary>
    public const int DemandesEnAttente = 3;

    /// <summary>Chiffres du portefeuille : les clients créés depuis le démarrage s'y ajoutent.</summary>
    private ResumePortefeuille Resume(DateTimeOffset maintenant) => new(NombreClients + _crees.Count, 12 + _crees.Count, EncoursTotal, 4.2m,
        18 + _crees.Count, 11 + _crees.Values.Count(c => c.Demande.ComptePrincipal == TypeCompte.Epargne),
        Portefeuille(maintenant).Count(c => c.Acces == AccesEnLigne.Actif), DemandesRestantes().Count);

    public static Guid IdDe(int numero) => Guid.Parse($"3b0d6c1e-0000-4000-8000-{numero:D12}");

    /// <summary>Identifiant stable d'un compte de démonstration, dérivé de son numéro (CPT-0091).</summary>
    public static Guid IdCompte(string numero) => new(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes("compte:" + numero)));

    /// <summary>Accès gelés ou réactivés et événements ajoutés au journal, par client.</summary>
    private readonly ConcurrentDictionary<Guid, EtatFiche> _etats = new();

    private sealed class EtatFiche
    {
        public AccesEnLigne? Acces { get; set; }
        public List<EvenementFiche> Journal { get; } = [];
        public List<CompteClient> ComptesOuverts { get; } = [];
        public CoordonneesClient? Coordonnees { get; set; }

        /// <summary>Comptes bloqués ou débloqués depuis le démarrage, par numéro.</summary>
        public Dictionary<string, StatutCompte> Statuts { get; } = [];
    }

    /// <summary>Clé d'idempotence → numéro du compte ouvert.</summary>
    private readonly ConcurrentDictionary<Guid, string> _ouvertures = new();

    private int _prochainNumero = 5000;

    /// <summary>Clients créés depuis le démarrage (numéros CLI-000249 et suivants).</summary>
    private readonly ConcurrentDictionary<Guid, ClientCree> _crees = new();

    /// <summary>Clé d'idempotence → client créé.</summary>
    private readonly ConcurrentDictionary<Guid, ResultatCreationClient> _creations = new();

    private int _prochainClient = NombreClients;

    /// <summary>Demandes d'ouverture acceptées par une création de client.</summary>
    internal ConcurrentDictionary<Guid, Guid> OuverturesAcceptees { get; } = new();

    private sealed record ClientCree(Modele Modele, DemandeClient Demande, DateTimeOffset CreeLe, string Compte, string Auteur);

    private Modele? Trouver(Guid id) =>
        Modeles.Value.FirstOrDefault(m => IdDe(m.Numero) == id) ?? (_crees.TryGetValue(id, out var c) ? c.Modele : null);

    public const decimal DepotMinimum = 10_000m;

    private void SimulerPanne()
    {
        if (string.Equals(demo.Value.EtatClients?.Trim(), "erreur", StringComparison.OrdinalIgnoreCase))
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
    }

    public Task<PortefeuilleClients> ListerPortefeuilleAsync(Guid conseillerId, RechercheClients recherche, CancellationToken ct)
    {
        SimulerPanne();

        var texte = recherche.Texte?.Trim();
        var resultat = Portefeuille(horloge.GetUtcNow())
            .Where(c => Correspond(c, recherche.Filtre))
            .Where(c => string.IsNullOrEmpty(texte) || Contient(c.NomComplet, texte) || Contient(c.NumeroClient, texte))
            .ToList();

        var taille = Math.Clamp(recherche.Taille, 1, 100);
        var pages = Math.Max(1, (int)Math.Ceiling(resultat.Count / (double)taille));
        var page = Math.Clamp(recherche.Page, 1, pages);
        return Task.FromResult(new PortefeuilleClients(Resume(horloge.GetUtcNow()),
            resultat.Skip((page - 1) * taille).Take(taille).ToList(), resultat.Count, page, taille));
    }

    /// <summary>Demandes restantes : les trois de démonstration, moins celles déjà traitées.</summary>
    public Task<int> DemandesAccesEnAttenteAsync(Guid conseillerId, CancellationToken ct) => Task.FromResult(DemandesRestantes().Count);

    private static bool Correspond(ClientResume c, FiltreClients f) => f switch
    {
        FiltreClients.Particuliers => c.Type == TypeClient.Particulier,
        FiltreClients.Professionnels => c.Type == TypeClient.Professionnel,
        FiltreClients.AccesActif => c.Acces == AccesEnLigne.Actif,
        FiltreClients.AccesGele => c.Acces == AccesEnLigne.Gele,
        FiltreClients.SansAcces => c.Acces == AccesEnLigne.SansAcces,
        _ => true
    };

    /// <summary>Sans tenir compte de la casse ni des accents (« houenou » trouve « Houénou »).</summary>
    private static bool Contient(string source, string texte) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(source, texte,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    // ---------- Données ----------

    /// <param name="Cree">Client créé depuis le démarrage : sa fiche vient de <see cref="_crees"/>.</param>
    private sealed record Modele(string Prenom, string Nom, TypeClient Type, int Numero, int Comptes, decimal Encours,
        AccesEnLigne Acces, int Jours, int Heure, int Minute, bool Cree = false);

    private static readonly Modele[] Exemples =
    [
        new("Akpédjé", "Houénou", TypeClient.Particulier, 231, 2, 4_734_300m, AccesEnLigne.Actif, 0, 13, 2),
        new("Koffi", "Dossou", TypeClient.Professionnel, 198, 3, 18_920_000m, AccesEnLigne.Actif, 1, 16, 40),
        new("Rachidatou", "Bello", TypeClient.Particulier, 245, 1, 620_500m, AccesEnLigne.Gele, 7, 9, 12),
        new("Sèna", "Agbokou", TypeClient.Particulier, 172, 2, 2_115_750m, AccesEnLigne.Actif, 8, 11, 28),
        new("Florent", "Ahouansou", TypeClient.Professionnel, 154, 4, 36_480_000m, AccesEnLigne.SansAcces, 10, 15, 3),
        new("Nafissatou", "Saka", TypeClient.Particulier, 140, 1, 348_200m, AccesEnLigne.Actif, 11, 10, 51),
        new("Ghislain", "Zinsou", TypeClient.Particulier, 127, 2, 1_904_000m, AccesEnLigne.Actif, 13, 17, 22),
        new("Mireille", "Tossou", TypeClient.Particulier, 118, 1, 95_000m, AccesEnLigne.SansAcces, 17, 8, 47),
    ];

    private static readonly string[] Prenoms =
    [
        "Adjoa", "Codjo", "Kossi", "Afi", "Yao", "Ablawa", "Sessi", "Mawulé", "Romuald", "Prudence", "Eulalie", "Gildas",
        "Hervé", "Bernadette", "Chantal", "Euloge", "Fifamè", "Gisèle", "Honorat", "Ida", "Jacques", "Léonce", "Mathias",
        "Nadège", "Olga", "Parfait", "Rosine", "Sylvain", "Thérèse", "Ulrich", "Victoire", "Wilfried", "Yolande",
        "Zéphirin", "Aïcha", "Bachirou", "Moussa", "Rafiatou", "Souleymane", "Zénabou"
    ];

    private static readonly string[] Noms =
    [
        "Adjovi", "Agossou", "Ahouandjinou", "Akakpo", "Amoussou", "Assogba", "Avocè", "Azonhiho", "Bocovo", "Chabi",
        "Dagba", "Dégbé", "Djossou", "Gbaguidi", "Glèlè", "Hounsou", "Houngbo", "Kiki", "Kpadonou", "Lokossou",
        "Mensah", "Nouatin", "Padonou", "Quenum", "Sossou", "Tchibozo", "Tokpanou", "Vodounou", "Yessoufou", "Zannou"
    ];

    private static readonly string[] Entreprises =
    [
        "Boulangerie du Littoral", "Pharmacie Les Cocotiers", "Transports Agbodjan SARL", "Quincaillerie Saint-Michel",
        "Cabinet Dégbé & Associés", "Garage Moderne de Cadjèhoun", "Restaurant La Lagune", "Imprimerie Nouvelle Aurore",
        "Ferme Avicole de Pahou", "Librairie Notre-Dame", "Agence de voyages Tokpa", "Atelier Couture Fifamè",
        "Menuiserie Houngbo & Fils", "Clinique dentaire du Plateau", "Groupement des maraîchers de Houéyiho",
        "Société Béninoise de Froid SARL"
    ];

    /// <summary>Gabarit sans dates, calculé une fois (seule la date du jour varie ensuite).</summary>
    private static readonly Lazy<Modele[]> Modeles = new(Generer);

    private static Modele[] Generer()
    {
        var alea = new Random(2026);
        var numerosPris = Exemples.Select(m => m.Numero).ToHashSet();
        var numeros = Enumerable.Range(1, NombreClients).Where(n => !numerosPris.Contains(n)).ToArray();
        var restants = numeros.Length;

        // Accès : 191 actifs au total (5 parmi les exemples), 9 gelés (1), le reste sans accès.
        var acces = Enumerable.Repeat(AccesEnLigne.Actif, AccesActifs - Exemples.Count(m => m.Acces == AccesEnLigne.Actif))
            .Concat(Enumerable.Repeat(AccesEnLigne.Gele, 9 - Exemples.Count(m => m.Acces == AccesEnLigne.Gele)))
            .ToList();
        acces.AddRange(Enumerable.Repeat(AccesEnLigne.SansAcces, restants - acces.Count));
        var accesMelanges = acces.OrderBy(_ => alea.Next()).ToArray();

        // Encours : poids aléatoires ramenés au total du portefeuille, arrondis à 50 F.
        var resteEncours = EncoursTotal - Exemples.Sum(m => m.Encours);
        var poids = Enumerable.Range(0, restants).Select(_ => Math.Pow(alea.NextDouble(), 2.5) + 0.01).ToArray();
        var somme = poids.Sum();
        var encours = poids.Select(p => Math.Round((decimal)(p / somme) * resteEncours / 50m) * 50m).ToArray();
        encours[^1] += resteEncours - encours.Sum();

        var entreprise = 0;
        var generes = new Modele[restants];
        for (var i = 0; i < restants; i++)
        {
            var pro = alea.NextDouble() < 0.15;
            var (prenom, nom) = pro && entreprise < Entreprises.Length && alea.NextDouble() < 0.6
                ? ("", Entreprises[entreprise++])
                : (Prenoms[alea.Next(Prenoms.Length)], Noms[alea.Next(Noms.Length)]);
            generes[i] = new Modele(prenom, nom, pro ? TypeClient.Professionnel : TypeClient.Particulier, numeros[i],
                alea.Next(1, pro ? 5 : 4), encours[i], accesMelanges[i], 18 + alea.Next(0, 180), alea.Next(8, 18), alea.Next(0, 60));
        }
        return [.. Exemples, .. generes];
    }

    private IEnumerable<ClientResume> Portefeuille(DateTimeOffset maintenant) =>
        Modeles.Value.Concat(_crees.Values.Select(c => c.Modele)).Select(m => Resumer(m, maintenant)).OrderByDescending(c => c.DerniereOperation);

    private ClientResume Resumer(Modele m, DateTimeOffset maintenant)
    {
        var aujourdhui = Format.EnAgence(maintenant);
        var id = IdDe(m.Numero);
        var etat = _etats.TryGetValue(id, out var e) ? e : null;
        var acces = etat?.Acces ?? m.Acces;
        int ouverts;
        if (etat is null) ouverts = 0; else lock (etat) ouverts = etat.ComptesOuverts.Count;
        return new ClientResume(id, m.Prenom, m.Nom, m.Type, $"CLI-{m.Numero:D6}", m.Comptes + ouverts, m.Encours, acces,
            new DateTimeOffset(aujourdhui.Year, aujourdhui.Month, aujourdhui.Day, m.Heure, m.Minute, 0, aujourdhui.Offset).AddDays(-m.Jours));
    }

    // ---------- Fiche client ----------

    public Task<FicheClient?> LireFicheAsync(Acteur conseiller, Guid clientId, CancellationToken ct)
    {
        SimulerPanne();
        var modele = Trouver(clientId);
        if (modele is null) return Task.FromResult<FicheClient?>(null);

        var maintenant = horloge.GetUtcNow();
        var etat = _etats.GetOrAdd(clientId, _ => new EtatFiche());
        lock (etat)
        {
            // Une consultation par conseiller et par quart d'heure : les filtres de la fiche ne remplissent pas le journal.
            var derniere = etat.Journal.LastOrDefault(j => j.Auteur == conseiller.Login && j.Action == ActionConsultation);
            if (derniere is null || maintenant - derniere.Quand > TimeSpan.FromMinutes(15))
                etat.Journal.Add(new EvenementFiche(maintenant, conseiller.Login, ActionConsultation, false));
        }
        return Task.FromResult<FicheClient?>(Fiche(modele, conseiller, etat, maintenant));
    }

    public Task<ResultatAcces> ChangerAccesEnLigneAsync(Acteur conseiller, Guid clientId, DecisionAcces decision, string motif, CancellationToken ct)
    {
        SimulerPanne();
        var modele = Trouver(clientId);
        if (modele is null) return Task.FromResult(ResultatAcces.Introuvable);

        var etat = _etats.GetOrAdd(clientId, _ => new EtatFiche());
        lock (etat)
        {
            var actuel = etat.Acces ?? modele.Acces;
            var (attendu, nouveau, action) = decision == DecisionAcces.Geler
                ? (AccesEnLigne.Actif, AccesEnLigne.Gele, "Gel de l'accès en ligne")
                : (AccesEnLigne.Gele, AccesEnLigne.Actif, "Réactivation de l'accès en ligne");
            if (actuel != attendu) return Task.FromResult(ResultatAcces.SansEffet);
            etat.Acces = nouveau;
            etat.Journal.Add(new EvenementFiche(horloge.GetUtcNow(), conseiller.Login, action, decision == DecisionAcces.Geler));
        }
        return Task.FromResult(ResultatAcces.Fait);
    }

    public Task<ResultatOuverture> OuvrirCompteAsync(Acteur conseiller, DemandeOuverture demande, CancellationToken ct)
    {
        SimulerPanne();
        var modele = Trouver(demande.ClientId);
        if (modele is null) return Task.FromResult(new ResultatOuverture(IssueOuverture.Introuvable));

        var etat = _etats.GetOrAdd(demande.ClientId, _ => new EtatFiche());
        lock (etat)
        {
            if (_ouvertures.TryGetValue(demande.Cle, out var deja))
                return Task.FromResult(new ResultatOuverture(IssueOuverture.Ouvert, deja));

            if (demande.DepotInitial < DepotMinimum)
                return Refus($"Le dépôt initial doit être d'au moins {Format.Francs(DepotMinimum)}.");
            if (demande.Type == TypeCompte.Professionnel && string.IsNullOrWhiteSpace(demande.Justificatif))
                return Refus("Un compte professionnel exige la référence d'un justificatif (RCCM).");
            if (demande.Origine == OrigineDepot.Virement)
            {
                var source = Fiche(modele, conseiller, etat, horloge.GetUtcNow()).Comptes.FirstOrDefault(c => c.Numero == demande.CompteSource);
                if (source is null || source.Type == TypeCompte.Epargne)
                    return Refus("Le compte à débiter n'est pas un compte courant de ce client.");
                if (source.Statut != StatutCompte.Actif)
                    return Refus($"Le compte {source.Numero} n'est pas actif.");
                if (source.Solde < demande.DepotInitial)
                    return Refus($"Solde insuffisant sur {source.Numero} ({Format.Francs(source.Solde)}).");
            }

            var numero = $"CPT-{Interlocked.Increment(ref _prochainNumero):D4}";
            var maintenant = horloge.GetUtcNow();
            etat.ComptesOuverts.Add(new CompteClient(IdCompte(numero), numero, demande.Type, 0m, StatutCompte.Actif, DateOnly.FromDateTime(Format.EnAgence(maintenant).DateTime)));
            etat.Journal.Add(new EvenementFiche(maintenant, conseiller.Login,
                $"Ouverture du compte {VueType(demande.Type)} {numero}", false));
            _ouvertures[demande.Cle] = numero;
            return Task.FromResult(new ResultatOuverture(IssueOuverture.Ouvert, numero));
        }

        static Task<ResultatOuverture> Refus(string raison) => Task.FromResult(new ResultatOuverture(IssueOuverture.Refuse, Refus: raison));
    }

    private static string VueType(TypeCompte t) => t switch
    {
        TypeCompte.Epargne => "épargne",
        TypeCompte.Professionnel => "professionnel",
        _ => "courant"
    };

    public const string ActionConsultation = "A consulté la fiche";

    private static readonly string[] Quartiers =
        ["Cotonou, Fidjrossè", "Cotonou, Cadjèhoun", "Cotonou, Akpakpa", "Cotonou, Gbégamey", "Abomey-Calavi, Godomey",
         "Porto-Novo, Ouando", "Cotonou, Haie Vive", "Abomey-Calavi, Zogbadjè", "Ouidah, Pahou", "Cotonou, Agla"];

    private static readonly (string Libelle, SensMouvement Sens, decimal Min, decimal Max)[] TypesOperations =
    [
        ("Virement reçu", SensMouvement.Credit, 25_000, 400_000),
        ("Dépôt en espèces", SensMouvement.Credit, 10_000, 250_000),
        ("Salaire", SensMouvement.Credit, 150_000, 650_000),
        ("Retrait guichet", SensMouvement.Debit, 5_000, 150_000),
        ("Facture électricité", SensMouvement.Debit, 4_000, 35_000),
        ("Paiement mobile", SensMouvement.Debit, 1_000, 60_000),
        ("Virement émis", SensMouvement.Debit, 20_000, 300_000),
        ("Frais de tenue de compte", SensMouvement.Debit, 1_500, 1_500),
    ];

    private FicheClient Fiche(Modele m, Acteur conseiller, EtatFiche etat, DateTimeOffset maintenant)
    {
        var client = Resumer(m, maintenant);
        var jour = DateOnly.FromDateTime(Format.EnAgence(maintenant).DateTime);
        var aujourdhui = Format.EnAgence(maintenant);
        DateTimeOffset A(int joursAvant, int h, int min) =>
            new DateTimeOffset(aujourdhui.Year, aujourdhui.Month, aujourdhui.Day, h, min, 0, aujourdhui.Offset).AddDays(-joursAvant);
        var referent = FakeAuthApi.Employes.FirstOrDefault(e => e.Id == conseiller.Id)?.Nom ?? "A. Hounkpè";

        DateOnly depuis;
        DateOnly? verifiee;
        List<CompteClient> comptes;
        List<OperationClient> operations;
        AccesEnLigneClient acces;
        CoordonneesClient coordonnees;
        List<EvenementFiche> journal;

        if (m.Cree && _crees.TryGetValue(IdDe(m.Numero), out var cree))
        {
            var d = cree.Demande;
            depuis = DateOnly.FromDateTime(Format.EnAgence(cree.CreeLe).DateTime);
            verifiee = depuis;
            comptes = [new(IdCompte(cree.Compte), cree.Compte, d.ComptePrincipal, 0m, StatutCompte.Actif, depuis)];
            operations = [];
            acces = new AccesEnLigneClient(client.Acces, null, null, false);
            coordonnees = new CoordonneesClient(d.Telephone, d.Email ?? "", d.Adresse);
            journal =
            [
                new(cree.CreeLe, cree.Auteur, $"Création du client {client.NumeroClient}", false),
                new(cree.CreeLe, cree.Auteur, $"Ouverture du compte {VueType(d.ComptePrincipal)} {cree.Compte}", false),
            ];
        }
        else if (m.Numero == 231)
        {
            // Akpédjé Houénou : fiche écrite à la main
            depuis = new DateOnly(2021, 3, 3);
            verifiee = new DateOnly(2021, 3, 14);
            comptes =
            [
                new(IdCompte("CPT-0091"), "CPT-0091", TypeCompte.Courant, 1_254_300m, StatutCompte.Actif, new DateOnly(2021, 3, 3)),
                new(IdCompte("CPT-0112"), "CPT-0112", TypeCompte.Epargne, 3_480_000m, StatutCompte.Actif, new DateOnly(2023, 8, 19)),
            ];
            operations =
            [
                new("Virement reçu", A(0, 13, 2), "CPT-0091", 150_000m, SensMouvement.Credit),
                new("Retrait guichet", A(6, 10, 15), "CPT-0091", 20_000m, SensMouvement.Debit),
                new("Facture électricité", A(9, 8, 30), "CPT-0091", 12_500m, SensMouvement.Debit),
                new("Salaire", A(15, 7, 0), "CPT-0091", 410_000m, SensMouvement.Credit),
                new("Paiement mobile", A(18, 19, 42), "CPT-0091", 8_000m, SensMouvement.Debit),
                new("Versement épargne", A(20, 9, 5), "CPT-0112", 100_000m, SensMouvement.Credit),
            ];
            acces = new AccesEnLigneClient(client.Acces, client.Acces == AccesEnLigne.SansAcces ? null : new DateOnly(2021, 3, 21), A(1, 21, 14), true);
            coordonnees = new CoordonneesClient("+229 01 97 45 45 12", "a.houenou@mail.bj", "Cotonou, Fidjrossè");
            journal =
            [
                new(A(6, 10, 15), "guichet.01", "Retrait de 20 000 F sur CPT-0091", false),
                new(new DateTimeOffset(2023, 8, 19, 10, 30, 0, Format.HeureAgence), "conseiller.02", "Ouverture du compte épargne CPT-0112", false),
            ];
        }
        else
        {
            var alea = new Random(m.Numero * 7919);
            depuis = jour.AddDays(-(m.Jours + 120 + alea.Next(0, 2400)));
            verifiee = alea.NextDouble() < 0.9 ? depuis.AddDays(alea.Next(2, 20)) : null;

            comptes = [];
            var reste = m.Encours;
            for (var i = 0; i < m.Comptes; i++)
            {
                var type = i == 0 ? (m.Type == TypeClient.Professionnel ? TypeCompte.Professionnel : TypeCompte.Courant) : TypeCompte.Epargne;
                var solde = i == m.Comptes - 1 ? reste : Math.Round(reste * (decimal)(0.3 + alea.NextDouble() * 0.4) / 50m) * 50m;
                reste -= solde;
                var ouvert = i == 0 ? depuis : depuis.AddDays(alea.Next(30, Math.Max(31, jour.DayNumber - depuis.DayNumber)));
                // CPT-0091 et CPT-0112 sont les comptes d'A. Houénou : jamais réutilisés.
                var n = m.Numero * 4 + i;
                if (n is 91 or 112) n += 1000;
                // Quelques comptes d'épargne bloqués, pour le filtre « Bloqués » de l'écran Comptes.
                var statut = i > 0 && m.Numero % 13 == 0 ? StatutCompte.Bloque : StatutCompte.Actif;
                comptes.Add(new(IdCompte($"CPT-{n:D4}"), $"CPT-{n:D4}", type, solde, statut, ouvert));
            }

            operations = [];
            for (var i = 0; i < 7; i++)
            {
                var t = TypesOperations[alea.Next(TypesOperations.Length)];
                var montant = t.Min == t.Max ? t.Min : Math.Round((t.Min + (t.Max - t.Min) * (decimal)alea.NextDouble()) / 500m) * 500m;
                var compte = comptes[alea.NextDouble() < 0.8 ? 0 : alea.Next(comptes.Count)].Numero;
                var date = i == 0 ? client.DerniereOperation!.Value : A(m.Jours + i * 3 + alea.Next(0, 3), alea.Next(7, 20), alea.Next(0, 60));
                operations.Add(new(t.Libelle, date, compte, montant, t.Sens));
            }
            operations = operations.OrderByDescending(o => o.Date).ToList();

            acces = new AccesEnLigneClient(client.Acces,
                client.Acces == AccesEnLigne.SansAcces && etat.Acces is null ? null : depuis.AddDays(alea.Next(5, 60)),
                client.Acces == AccesEnLigne.SansAcces ? null : A(alea.Next(0, 12), alea.Next(7, 23), alea.Next(0, 60)),
                alea.NextDouble() < 0.7);

            var identifiant = Ascii(string.IsNullOrEmpty(m.Prenom)
                ? "contact@" + new string(m.Nom.Where(char.IsLetter).Take(14).ToArray())
                : $"{m.Prenom[0]}.{m.Nom}@mail");
            var courriel = identifiant + ".bj";
            coordonnees = new CoordonneesClient(
                $"+229 01 {alea.Next(90, 99)} {alea.Next(10, 99)} {alea.Next(10, 99)} {alea.Next(10, 99)}",
                courriel.ToLowerInvariant(),
                Quartiers[alea.Next(Quartiers.Length)]);

            journal = [new(new DateTimeOffset(depuis.ToDateTime(new TimeOnly(10, 0)), Format.HeureAgence), "conseiller.02", $"Ouverture du compte {comptes[0].Numero}", false)];
            if (operations.FirstOrDefault(o => o.Libelle == "Retrait guichet") is { } retrait)
                journal.Insert(0, new(retrait.Date, "guichet.01", $"Retrait de {Format.Francs(retrait.Montant)} sur {retrait.Compte}", false));
        }

        lock (etat)
        {
            journal.AddRange(etat.Journal);
            comptes.AddRange(etat.ComptesOuverts);
            for (var i = 0; i < comptes.Count; i++)
                if (etat.Statuts.TryGetValue(comptes[i].Numero, out var statut)) comptes[i] = comptes[i] with { Statut = statut };
            if (etat.Coordonnees is { } modifiees) coordonnees = modifiees;
        }
        return new FicheClient(client, depuis, verifiee, comptes, operations, acces, coordonnees, referent,
            journal.OrderByDescending(j => j.Quand).ToList());
    }

    // ---------- Comptes ----------

    /// <summary>Tous les comptes du portefeuille (fiches générées), avec leur titulaire.</summary>
    private List<(CompteResume Compte, FicheClient Fiche)> TousLesComptes(Guid conseillerId, DateTimeOffset maintenant)
    {
        var acteur = new Acteur(conseillerId, "");
        var resultat = new List<(CompteResume, FicheClient)>();
        foreach (var m in Modeles.Value.Concat(_crees.Values.Select(c => c.Modele)))
        {
            var etat = _etats.TryGetValue(IdDe(m.Numero), out var e) ? e : new EtatFiche();
            var fiche = Fiche(m, acteur, etat, maintenant);
            foreach (var c in fiche.Comptes)
                resultat.Add((Resumer(c, fiche), fiche));
        }
        return resultat;
    }

    private static CompteResume Resumer(CompteClient c, FicheClient f) => new(c.Id, c.Numero, c.Type, c.Solde, c.Statut, c.OuvertLe,
        f.Client.Id, f.Client.NomComplet, f.Client.NumeroClient, f.Operations.Where(o => o.Compte == c.Numero).Select(o => (DateTimeOffset?)o.Date).FirstOrDefault());

    public Task<PortefeuilleComptes> ListerComptesAsync(Guid conseillerId, RechercheComptes recherche, CancellationToken ct)
    {
        SimulerPanne();
        var tous = TousLesComptes(conseillerId, horloge.GetUtcNow()).Select(x => x.Compte).ToList();
        var resume = new ResumeComptes(tous.Count, tous.Sum(c => c.Solde),
            tous.Count(c => c.Type == TypeCompte.Courant), tous.Count(c => c.Type == TypeCompte.Epargne),
            tous.Count(c => c.Type == TypeCompte.Professionnel), tous.Count(c => c.Statut == StatutCompte.Bloque));

        var texte = recherche.Texte?.Trim();
        var filtres = tous
            .Where(c => recherche.Type is null || c.Type == recherche.Type)
            .Where(c => recherche.Statut is null || c.Statut == recherche.Statut)
            .Where(c => string.IsNullOrEmpty(texte) || Contient(c.Numero, texte) || Contient(c.Titulaire, texte) || Contient(c.NumeroClient, texte))
            .OrderByDescending(c => c.DerniereOperation ?? DateTimeOffset.MinValue).ThenBy(c => c.Numero, StringComparer.Ordinal)
            .ToList();

        var taille = Math.Clamp(recherche.Taille, 1, 100);
        var pages = Math.Max(1, (int)Math.Ceiling(filtres.Count / (double)taille));
        var page = Math.Clamp(recherche.Page, 1, pages);
        return Task.FromResult(new PortefeuilleComptes(resume, filtres.Skip((page - 1) * taille).Take(taille).ToList(), filtres.Count, page, taille));
    }

    public Task<DetailCompte?> LireCompteAsync(Acteur conseiller, string numero, CancellationToken ct)
    {
        SimulerPanne();
        var trouve = TousLesComptes(conseiller.Id, horloge.GetUtcNow())
            .FirstOrDefault(x => string.Equals(x.Compte.Numero, numero, StringComparison.OrdinalIgnoreCase));
        if (trouve.Fiche is null) return Task.FromResult<DetailCompte?>(null);
        var operations = trouve.Fiche.Operations.Where(o => o.Compte == trouve.Compte.Numero).ToList();
        return Task.FromResult<DetailCompte?>(new DetailCompte(trouve.Compte, trouve.Fiche.Client, operations));
    }

    private readonly ConcurrentDictionary<Guid, string> _virements = new();

    /// <summary>Le virement reste en attente d'un comptable : les soldes de la démonstration ne changent pas.</summary>
    public Task<ResultatVirement> VirerAsync(Acteur conseiller, DemandeVirement demande, CancellationToken ct)
    {
        SimulerPanne();
        var maintenant = horloge.GetUtcNow();
        var comptes = TousLesComptes(conseiller.Id, maintenant).Select(x => x.Compte).ToList();
        var source = comptes.FirstOrDefault(c => c.Id == demande.CompteSourceId);
        if (source is null) return Task.FromResult(new ResultatVirement(IssueVirement.Introuvable));
        var destination = comptes.FirstOrDefault(c => c.Numero == demande.NumeroDestination);
        var refus = destination is null || !string.Equals(destination.Titulaire, demande.Beneficiaire, StringComparison.CurrentCultureIgnoreCase)
            ? "Aucun compte ne correspond à ce numéro et à ce nom. Vérifiez les deux avec le client."
            : source.Statut != StatutCompte.Actif ? $"Le compte {source.Numero} est bloqué."
            : demande.Montant > source.Solde ? $"Solde insuffisant sur le compte {source.Numero}."
            : null;
        return Task.FromResult(refus is not null
            ? new ResultatVirement(IssueVirement.Refuse, Refus: refus)
            : new ResultatVirement(IssueVirement.Enregistre,
                _virements.GetOrAdd(demande.Cle, _ => $"TX-{Format.EnAgence(maintenant):yyyyMMdd}-{_virements.Count + 1:D4}")));
    }

    // ---------- Accès en ligne ----------

    /// <summary>Demandes de démonstration : deux clients des exemples sans accès, et un client généré.</summary>
    private static readonly (int Client, int JoursAvant, int Heure, int Minute, string Canal, bool Identite)[] DemandesDemo =
    [
        (118, 3, 11, 40, "Application StarBank", true),
        (154, 1, 16, 2, "Agence de Cadjèhoun", true),
        (PremierSansAcces(), 0, 9, 14, "Application StarBank", false),
    ];

    private static int PremierSansAcces() =>
        Modeles.Value.Skip(Exemples.Length).First(m => m.Acces == AccesEnLigne.SansAcces).Numero;

    public static Guid IdDemande(int client) => Guid.Parse($"d3e4a0c5-0000-4000-8000-{client:D12}");

    /// <summary>Demandes déjà traitées (activées ou refusées).</summary>
    private readonly ConcurrentDictionary<Guid, DecisionDemande> _demandesTraitees = new();

    private List<(Guid Id, int Client, int JoursAvant, int Heure, int Minute, string Canal, bool Identite)> DemandesRestantes()
    {
        var aujourdhui = Format.EnAgence(horloge.GetUtcNow());
        var agence = _demandesAgence.Select(d =>
        {
            var quand = Format.EnAgence(d.Value.Quand);
            return (d.Value.Id, d.Key, aujourdhui.Date.Subtract(quand.Date).Days, quand.Hour, quand.Minute, "Agence", true);
        });
        return DemandesDemo.Where(d => !_demandesTraitees.ContainsKey(IdDemande(d.Client)))
            .Select(d => (IdDemande(d.Client), d.Client, d.JoursAvant, d.Heure, d.Minute, d.Canal, d.Identite))
            .Concat(agence).ToList();
    }

    public Task<PortefeuilleAcces> ListerAccesAsync(Guid conseillerId, RechercheAcces recherche, CancellationToken ct)
    {
        SimulerPanne();
        var maintenant = horloge.GetUtcNow();
        var aujourdhui = Format.EnAgence(maintenant);
        var clients = Portefeuille(maintenant).ToList();

        var demandes = DemandesRestantes()
            .Select(d => new DemandeAcces(d.Id, clients.First(c => c.Id == IdDe(d.Client)),
                new DateTimeOffset(aujourdhui.Year, aujourdhui.Month, aujourdhui.Day, d.Heure, d.Minute, 0, aujourdhui.Offset).AddDays(-d.JoursAvant),
                d.Canal, d.Identite))
            .OrderBy(d => d.Recue).ToList();

        var etat = recherche.Filtre == FiltreAcces.Geles ? AccesEnLigne.Gele : AccesEnLigne.Actif;
        var texte = recherche.Texte?.Trim();
        var filtres = clients.Where(c => c.Acces == etat)
            .Where(c => string.IsNullOrEmpty(texte) || Contient(c.NomComplet, texte) || Contient(c.NumeroClient, texte))
            .ToList();

        var taille = Math.Clamp(recherche.Taille, 1, 100);
        var pages = Math.Max(1, (int)Math.Ceiling(filtres.Count / (double)taille));
        var page = Math.Clamp(recherche.Page, 1, pages);
        var acteur = new Acteur(conseillerId, "");
        var acces = filtres.Skip((page - 1) * taille).Take(taille).Select(c =>
        {
            var m = Trouver(c.Id)!;
            var e = _etats.TryGetValue(c.Id, out var x) ? x : new EtatFiche();
            var a = Fiche(m, acteur, e, maintenant).Acces;
            return new AccesResume(c, a.DerniereConnexion, a.DoubleAuthentification);
        }).ToList();

        return Task.FromResult(new PortefeuilleAcces(clients.Count(c => c.Acces == AccesEnLigne.Actif), clients.Count(c => c.Acces == AccesEnLigne.Gele),
            demandes, acces, filtres.Count, page, taille));
    }

    public Task<ResultatAcces> TraiterDemandeAccesAsync(Acteur conseiller, Guid demandeId, DecisionDemande decision, string motif, CancellationToken ct)
    {
        SimulerPanne();
        var demande = DemandesDemo.Where(d => IdDemande(d.Client) == demandeId).Select(d => (int?)d.Client).FirstOrDefault();
        var agence = _demandesAgence.Where(d => d.Value.Id == demandeId).Select(d => (int?)d.Key).FirstOrDefault()
                     ?? (_agenceTraitees.TryGetValue(demandeId, out var traitee) ? traitee : null);
        if ((demande ?? agence) is not { } numero) return Task.FromResult(ResultatAcces.Introuvable);

        var clientId = IdDe(numero);
        var etat = _etats.GetOrAdd(clientId, _ => new EtatFiche());
        lock (etat)
        {
            if (agence is not null ? !TraiterDemandeAgence(numero, demandeId) : !_demandesTraitees.TryAdd(demandeId, decision))
                return Task.FromResult(ResultatAcces.SansEffet);
            if (decision == DecisionDemande.Activer) etat.Acces = AccesEnLigne.Actif;
            etat.Journal.Add(new EvenementFiche(horloge.GetUtcNow(), conseiller.Login,
                decision == DecisionDemande.Activer
                    ? "Activation de l'accès en ligne · code en cours d'envoi par e-mail"
                    : "Refus de la demande d'accès en ligne", false));
        }
        return Task.FromResult(ResultatAcces.Fait);
    }

    public Task<ResultatAcces> EnvoyerNouveauCodeAsync(Acteur conseiller, Guid clientId, CancellationToken ct)
    {
        SimulerPanne();
        var modele = Trouver(clientId);
        if (modele is null) return Task.FromResult(ResultatAcces.Introuvable);
        var etat = _etats.GetOrAdd(clientId, _ => new EtatFiche());
        lock (etat)
        {
            if ((etat.Acces ?? modele.Acces) != AccesEnLigne.Actif) return Task.FromResult(ResultatAcces.SansEffet);
            etat.Journal.Add(new EvenementFiche(horloge.GetUtcNow(), conseiller.Login, "Nouveau code d'accès envoyé par e-mail", true));
        }
        return Task.FromResult(ResultatAcces.Fait);
    }

    public Task<ResultatAcces> ChangerBlocageCompteAsync(Acteur conseiller, Guid compteId, DecisionCompte decision, string motif, CancellationToken ct)
    {
        SimulerPanne();
        var maintenant = horloge.GetUtcNow();
        var trouve = TousLesComptes(conseiller.Id, maintenant).FirstOrDefault(x => x.Compte.Id == compteId);
        if (trouve.Fiche is null) return Task.FromResult(ResultatAcces.Introuvable);

        var etat = _etats.GetOrAdd(trouve.Fiche.Client.Id, _ => new EtatFiche());
        lock (etat)
        {
            var actuel = etat.Statuts.TryGetValue(trouve.Compte.Numero, out var s) ? s : trouve.Compte.Statut;
            var (attendu, nouveau, action) = decision == DecisionCompte.Bloquer
                ? (StatutCompte.Actif, StatutCompte.Bloque, $"Blocage du compte {trouve.Compte.Numero}")
                : (StatutCompte.Bloque, StatutCompte.Actif, $"Déblocage du compte {trouve.Compte.Numero}");
            if (actuel != attendu) return Task.FromResult(ResultatAcces.SansEffet);
            etat.Statuts[trouve.Compte.Numero] = nouveau;
            etat.Journal.Add(new EvenementFiche(maintenant, conseiller.Login, action, true));
        }
        return Task.FromResult(ResultatAcces.Fait);
    }

    /// <summary>Demandes créées en agence depuis le démarrage : numéro du client, heure de la demande.</summary>
    private readonly ConcurrentDictionary<int, (Guid Id, DateTimeOffset Quand)> _demandesAgence = new();

    /// <summary>Demandes d'agence déjà traitées : identifiant → numéro du client (un second traitement est sans effet).</summary>
    private readonly ConcurrentDictionary<Guid, int> _agenceTraitees = new();

    /// <summary>Sort la demande d'agence de la liste ; faux si elle était déjà traitée.</summary>
    private bool TraiterDemandeAgence(int numero, Guid demandeId)
    {
        if (!_demandesAgence.TryGetValue(numero, out var courante) || courante.Id != demandeId) return false;
        if (!_demandesAgence.TryRemove(numero, out _)) return false;
        _agenceTraitees[demandeId] = numero;
        return true;
    }

    public Task<IssueDemandeAcces> CreerDemandeAccesAsync(Acteur conseiller, Guid clientId, CancellationToken ct)
    {
        SimulerPanne();
        var modele = Trouver(clientId);
        if (modele is null) return Task.FromResult(IssueDemandeAcces.Introuvable);

        var etat = _etats.GetOrAdd(clientId, _ => new EtatFiche());
        lock (etat)
        {
            if ((etat.Acces ?? modele.Acces) != AccesEnLigne.SansAcces) return Task.FromResult(IssueDemandeAcces.AccesExistant);
            if (DemandesRestantes().Any(d => d.Client == modele.Numero)) return Task.FromResult(IssueDemandeAcces.DemandeEnCours);
            var maintenant = horloge.GetUtcNow();
            _demandesAgence[modele.Numero] = (Guid.NewGuid(), maintenant);
            etat.Journal.Add(new EvenementFiche(maintenant, conseiller.Login, "Demande d'accès en ligne créée en agence", false));
        }
        return Task.FromResult(IssueDemandeAcces.Creee);
    }

    public Task<ResultatAcces> ModifierCoordonneesAsync(Acteur conseiller, Guid clientId, CoordonneesClient coordonnees, string motif, CancellationToken ct)
    {
        SimulerPanne();
        var modele = Trouver(clientId);
        if (modele is null) return Task.FromResult(ResultatAcces.Introuvable);
        var maintenant = horloge.GetUtcNow();
        var etat = _etats.GetOrAdd(clientId, _ => new EtatFiche());
        lock (etat)
        {
            var actuelles = Fiche(modele, conseiller, etat, maintenant).Coordonnees;
            var changes = new List<string>();
            if (actuelles.Telephone != coordonnees.Telephone) changes.Add("téléphone");
            if (!string.Equals(actuelles.Email, coordonnees.Email, StringComparison.OrdinalIgnoreCase)) changes.Add("e-mail");
            if (actuelles.Adresse != coordonnees.Adresse) changes.Add("adresse");
            if (changes.Count == 0) return Task.FromResult(ResultatAcces.SansEffet);
            etat.Coordonnees = coordonnees;
            // Le journal nomme les champs changés, jamais leurs valeurs.
            etat.Journal.Add(new EvenementFiche(maintenant, conseiller.Login, $"Modification des coordonnées ({string.Join(", ", changes)})", true));
        }
        return Task.FromResult(ResultatAcces.Fait);
    }

    // ---------- Création d'un client ----------

    public Task<ResultatCreationClient> CreerClientAsync(Acteur conseiller, DemandeClient demande, CancellationToken ct)
    {
        SimulerPanne();
        lock (_creations)
        {
            if (_creations.TryGetValue(demande.Cle, out var deja)) return Task.FromResult(deja);

            if (demande.Type == TypeClient.Professionnel && string.IsNullOrWhiteSpace(demande.Rccm))
                return Refus("Un client professionnel exige son numéro RCCM.");
            if (demande.Type == TypeClient.Particulier && (demande.Piece is null || string.IsNullOrWhiteSpace(demande.NumeroPiece)))
                return Refus("Un client particulier exige une pièce d'identité.");
            if ((demande.Type == TypeClient.Professionnel) != (demande.ComptePrincipal == TypeCompte.Professionnel))
                return Refus("Le compte principal ne correspond pas au type de client.");

            var maintenant = horloge.GetUtcNow();
            if (Doublon(conseiller, demande, maintenant) is { } doublon) return Task.FromResult(doublon);
            if (demande.DemandeId is { } traitee && OuverturesAcceptees.ContainsKey(traitee)) return Refus("Cette demande d'ouverture a déjà été traitée.");

            var numero = Interlocked.Increment(ref _prochainClient);
            var id = IdDe(numero);
            var compte = $"CPT-{Interlocked.Increment(ref _prochainNumero):D4}";
            var heure = Format.EnAgence(maintenant);
            var modele = new Modele(demande.Prenom, demande.Nom, demande.Type, numero, 1, 0m, AccesEnLigne.SansAcces,
                0, heure.Hour, heure.Minute, Cree: true);
            _crees[id] = new ClientCree(modele, demande, maintenant, compte, conseiller.Login);
            var resultat = new ResultatCreationClient(IssueCreationClient.Cree, id, $"CLI-{numero:D6}", compte);
            _creations[demande.Cle] = resultat;
            if (demande.DemandeId is { } ouverture)
            {
                OuverturesAcceptees[ouverture] = id;
                _etats.GetOrAdd(id, _ => new EtatFiche()).Acces = AccesEnLigne.Actif;
            }
            return Task.FromResult(resultat);
        }

        static Task<ResultatCreationClient> Refus(string raison) =>
            Task.FromResult(new ResultatCreationClient(IssueCreationClient.Refuse, Refus: raison));
    }

    /// <summary>Même téléphone, même e-mail ou même pièce qu'un client existant (fiches générées comprises).</summary>
    private ResultatCreationClient? Doublon(Acteur conseiller, DemandeClient d, DateTimeOffset maintenant)
    {
        static string Chiffres(string t) => new(t.Where(char.IsAsciiDigit).ToArray());
        var telephone = Chiffres(d.Telephone);
        foreach (var m in Modeles.Value.Concat(_crees.Values.Select(c => c.Modele)))
        {
            var id = IdDe(m.Numero);
            var etat = _etats.TryGetValue(id, out var e) ? e : new EtatFiche();
            var fiche = Fiche(m, conseiller, etat, maintenant);
            string? champ = null;
            if (Chiffres(fiche.Coordonnees.Telephone) == telephone) champ = "téléphone";
            else if (d.Email is { Length: > 0 } email && string.Equals(fiche.Coordonnees.Email, email, StringComparison.OrdinalIgnoreCase)) champ = "e-mail";
            else if (d.NumeroPiece is { } piece && _crees.TryGetValue(id, out var c)
                     && string.Equals(c.Demande.NumeroPiece, piece, StringComparison.OrdinalIgnoreCase)) champ = "pièce d'identité";
            if (champ is not null)
                return new ResultatCreationClient(IssueCreationClient.Doublon, Existant: fiche.Client, Champ: champ);
        }
        return null;
    }

    /// <summary>« Akpédjé » → « akpedje » (adresses e-mail de démonstration).</summary>
    private static string Ascii(string texte)
    {
        var decompose = texte.Normalize(NormalizationForm.FormD);
        var sortie = new StringBuilder(decompose.Length);
        foreach (var c in decompose)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && c != ' ' && c != '\'' && c != '&')
                sortie.Append(c);
        return sortie.ToString();
    }
}
