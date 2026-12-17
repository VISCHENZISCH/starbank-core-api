using System.Globalization;
using System.Net;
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
/// </summary>
public sealed class FakeClientsApi(IOptions<DemoOptions> demo, TimeProvider horloge) : IClientsApi
{
    public const int NombreClients = 248;
    public const decimal EncoursTotal = 412_800_000m;
    public const int AccesActifs = 191;
    public const int DemandesEnAttente = 3;

    private static readonly ResumePortefeuille Resume = new(NombreClients, 12, EncoursTotal, 4.2m, 18, 11, AccesActifs, DemandesEnAttente);

    public static Guid IdDe(int numero) => Guid.Parse($"3b0d6c1e-0000-4000-8000-{numero:D12}");

    public Task<PortefeuilleClients> ListerPortefeuilleAsync(Guid conseillerId, RechercheClients recherche, CancellationToken ct)
    {
        if (string.Equals(demo.Value.EtatClients?.Trim(), "erreur", StringComparison.OrdinalIgnoreCase))
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");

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

    private static IEnumerable<ClientResume> Portefeuille(DateTimeOffset maintenant)
    {
        var aujourdhui = Format.EnAgence(maintenant);
        return Modeles.Value
            .Select(m => new ClientResume(IdDe(m.Numero), m.Prenom, m.Nom, m.Type, $"CLI-{m.Numero:D6}", m.Comptes, m.Encours, m.Acces,
                new DateTimeOffset(aujourdhui.Year, aujourdhui.Month, aujourdhui.Day, m.Heure, m.Minute, 0, aujourdhui.Offset).AddDays(-m.Jours)))
            .OrderByDescending(c => c.DerniereOperation);
    }
}
