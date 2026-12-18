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
/// Portefeuille de démonstration de 248 clients : les 8 de la maquette Liste-clients.dc.html en tête
/// (dates recalées sur aujourd'hui), puis 240 clients générés de façon déterministe, avec des totaux
/// cohérents avec les chiffres clés (encours 412,8 M FCFA, 191 accès actifs).
/// ApiCore:Demo:EtatClients = « erreur » simule une panne de l'API.
/// Fiches : celle d'Akpédjé Houénou reprend Fiche-client.dc.html, les autres sont générées à partir du numéro.
/// Les gels d'accès et le journal des fiches sont gardés en mémoire tant que l'application tourne.
/// </summary>
public sealed class FakeClientsApi(IOptions<DemoOptions> demo, TimeProvider horloge) : IClientsApi
{
    public const int NombreClients = 248;
    public const decimal EncoursTotal = 412_800_000m;
    public const int AccesActifs = 191;
    public const int DemandesEnAttente = 3;

    private static readonly ResumePortefeuille Resume = new(NombreClients, 12, EncoursTotal, 4.2m, 18, 11, AccesActifs, DemandesEnAttente);

    public static Guid IdDe(int numero) => Guid.Parse($"3b0d6c1e-0000-4000-8000-{numero:D12}");

    /// <summary>Accès gelés ou réactivés et événements ajoutés au journal, par client.</summary>
    private readonly ConcurrentDictionary<Guid, EtatFiche> _etats = new();

    private sealed class EtatFiche
    {
        public AccesEnLigne? Acces { get; set; }
        public List<EvenementFiche> Journal { get; } = [];
        public List<CompteClient> ComptesOuverts { get; } = [];
    }

    /// <summary>Clé d'idempotence → numéro du compte ouvert.</summary>
    private readonly ConcurrentDictionary<Guid, string> _ouvertures = new();

    private int _prochainNumero = 5000;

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
        return Task.FromResult(new PortefeuilleClients(Resume,
            resultat.Skip((page - 1) * taille).Take(taille).ToList(), resultat.Count, page, taille));
    }

    public Task<int> DemandesAccesEnAttenteAsync(Guid conseillerId, CancellationToken ct) => Task.FromResult(DemandesEnAttente);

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

    private sealed record Modele(string Prenom, string Nom, TypeClient Type, int Numero, int Comptes, decimal Encours,
        AccesEnLigne Acces, int Jours, int Heure, int Minute);

    private static readonly Modele[] Maquette =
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
        var numerosPris = Maquette.Select(m => m.Numero).ToHashSet();
        var numeros = Enumerable.Range(1, NombreClients).Where(n => !numerosPris.Contains(n)).ToArray();
        var restants = numeros.Length;

        // Accès : 191 actifs au total (5 dans la maquette), 9 gelés (1), le reste sans accès.
        var acces = Enumerable.Repeat(AccesEnLigne.Actif, AccesActifs - Maquette.Count(m => m.Acces == AccesEnLigne.Actif))
            .Concat(Enumerable.Repeat(AccesEnLigne.Gele, 9 - Maquette.Count(m => m.Acces == AccesEnLigne.Gele)))
            .ToList();
        acces.AddRange(Enumerable.Repeat(AccesEnLigne.SansAcces, restants - acces.Count));
        var accesMelanges = acces.OrderBy(_ => alea.Next()).ToArray();

        // Encours : poids aléatoires ramenés au total du portefeuille, arrondis à 50 F.
        var resteEncours = EncoursTotal - Maquette.Sum(m => m.Encours);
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
        return [.. Maquette, .. generes];
    }

    private IEnumerable<ClientResume> Portefeuille(DateTimeOffset maintenant) =>
        Modeles.Value.Select(m => Resumer(m, maintenant)).OrderByDescending(c => c.DerniereOperation);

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
        var modele = Modeles.Value.FirstOrDefault(m => IdDe(m.Numero) == clientId);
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
        var modele = Modeles.Value.FirstOrDefault(m => IdDe(m.Numero) == clientId);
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
        var modele = Modeles.Value.FirstOrDefault(m => IdDe(m.Numero) == demande.ClientId);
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
            etat.ComptesOuverts.Add(new CompteClient(numero, demande.Type, 0m, StatutCompte.Actif, DateOnly.FromDateTime(Format.EnAgence(maintenant).DateTime)));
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

        if (m.Numero == 231)
        {
            // Fiche-client.dc.html
            depuis = new DateOnly(2021, 3, 3);
            verifiee = new DateOnly(2021, 3, 14);
            comptes =
            [
                new("CPT-0091", TypeCompte.Courant, 1_254_300m, StatutCompte.Actif, new DateOnly(2021, 3, 3)),
                new("CPT-0112", TypeCompte.Epargne, 3_480_000m, StatutCompte.Actif, new DateOnly(2023, 8, 19)),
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
                comptes.Add(new($"CPT-{m.Numero * 4 + i:D4}", type, solde, StatutCompte.Actif, ouvert));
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
        }
        return new FicheClient(client, depuis, verifiee, comptes, operations, acces, coordonnees, referent,
            journal.OrderByDescending(j => j.Quand).ToList());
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
