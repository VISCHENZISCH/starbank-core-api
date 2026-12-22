using System.Globalization;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Administration.Supervision;

/// <param name="Niveau">0 (aucune action) à 4 (créneau le plus chargé de la période).</param>
public sealed record CreneauVue(int Nombre, int Niveau, string Description);

public sealed record JourChaleurVue(string Libelle, string LibelleComplet, IReadOnlyList<CreneauVue> Creneaux);

/// <summary>
/// Carte de chaleur « jour × créneau de deux heures » des actions sensibles du journal.
/// Une seule page du journal est lue : quand elle ne remonte pas assez loin, seuls les jours lus en entier sont montrés.
/// </summary>
public sealed record ChaleurVue(string SousTitre, string Resume, IReadOnlyList<string> Heures, IReadOnlyList<JourChaleurVue> Jours)
{
    /// <summary>Les mêmes actions, additionnées par jour.</summary>
    public HistogrammeVue? ParJour => HistogrammeVue.Depuis("Actions sensibles par jour", "",
        Jours.Select(j => new MesureHisto(char.ToUpperInvariant(j.LibelleComplet[0]) + j.LibelleComplet[1..].Split(' ')[0], j.LibelleComplet, j.Creneaux.Sum(c => c.Nombre))).ToList(),
        v => Format.Entier((int)v), v => Format.Entier((int)v),
        (veille, jour) => (jour.Valeur - veille.Valeur) switch { 0 => "comme la veille", > 0 and var e => $"{Format.Entier((int)e)} de plus que la veille", var e => $"{Format.Entier((int)-e)} de moins que la veille" });

    public const int Jours7 = 7;
    private const int HeuresParCreneau = 2;
    private static readonly string[] NomsJours = ["dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi"];

    public static ChaleurVue? Depuis(PageAudit page, DateTimeOffset maintenant)
    {
        var aujourdhui = DateOnly.FromDateTime(Format.EnAgence(maintenant).DateTime);
        var entrees = page.Entrees.Select(e => Format.EnAgence(e.Horodatage)).ToList();
        var nombreJours = Jours7;
        if (page.Total > page.Entrees.Count)
        {
            if (entrees.Count == 0) return null;
            // Le jour de l'entrée la plus ancienne est peut-être incomplet : il est écarté.
            nombreJours = Math.Min(Jours7, aujourdhui.DayNumber - DateOnly.FromDateTime(entrees.Min().DateTime).DayNumber);
            if (nombreJours < 1) return null;
        }

        var parCreneau = entrees.GroupBy(d => (DateOnly.FromDateTime(d.DateTime), d.Hour / HeuresParCreneau)).ToDictionary(g => g.Key, g => g.Count());
        var jours = Enumerable.Range(0, nombreJours).Select(i => aujourdhui.AddDays(i - nombreJours + 1)).ToList();
        var creneaux = 24 / HeuresParCreneau;
        int Nombre(DateOnly j, int c) => parCreneau.GetValueOrDefault((j, c));
        var max = jours.Max(j => Enumerable.Range(0, creneaux).Max(c => Nombre(j, c)));
        var total = jours.Sum(j => Enumerable.Range(0, creneaux).Sum(c => Nombre(j, c)));

        var lignes = jours.Select(j =>
        {
            var nom = NomsJours[(int)j.DayOfWeek];
            var complet = $"{nom} {j.Day} {Format.Mois[j.Month - 1]}";
            return new JourChaleurVue(nom[..3], complet, Enumerable.Range(0, creneaux).Select(c =>
            {
                var n = Nombre(j, c);
                var debut = c * HeuresParCreneau;
                return new CreneauVue(n, n == 0 ? 0 : Math.Clamp((int)Math.Ceiling(n * 4m / max), 1, 4),
                    $"{char.ToUpperInvariant(complet[0])}{complet[1..]}, {debut} h – {debut + HeuresParCreneau} h : {(n == 0 ? "aucune action" : VueTableauDeBordAdmin.Nombre(n, "action"))}");
            }).ToList());
        }).ToList();

        return new ChaleurVue(
            nombreJours == 1 ? "Aujourd'hui, par créneau de 2 h" : $"{nombreJours} derniers jours, par créneau de 2 h",
            Format.Entier(total),
            Enumerable.Range(0, creneaux).Select(c => (c * HeuresParCreneau).ToString(CultureInfo.InvariantCulture) + " h").ToList(), lignes);
    }
}

/// <param name="Longueur">Part du cercle, en centièmes (attribut SVG).</param>
/// <param name="Debut">Décalage du trait depuis le haut du cercle (attribut SVG).</param>
public sealed record PartVue(string Libelle, string Valeur, string Pourcentage, string Classe, string Longueur, string Debut);

/// <summary>Transactions par issue, en anneau.</summary>
public sealed record AnneauVue(string Total, IReadOnlyList<PartVue> Parts, int EnAttente)
{
    public static AnneauVue Depuis(StatistiquesAdmin st)
    {
        (string Libelle, int Nombre, string Classe)[] parts =
        [
            ("Validées", st.TransactionsValidees, "s-1"),
            ("Exécutées au guichet", st.TransactionsExecutees, "s-2"),
            ("Rejetées", st.TransactionsRejetees, "s-3"),
            ("En attente", st.TransactionsEnAttente, "s-4"),
        ];
        var total = parts.Sum(p => p.Nombre);
        var curseur = 0m;
        var vues = parts.Select(p =>
        {
            var part = total == 0 ? 0 : p.Nombre * 100m / total;
            // Un vide de 1,2 sépare deux parts ; une part minuscule garde un trait visible, la légende donne le chiffre exact.
            var vue = new PartVue(p.Libelle, Format.Entier(p.Nombre), part is > 0 and < 1 ? "< 1 %" : $"{Math.Round(part, MidpointRounding.AwayFromZero)} %", p.Classe,
                N(p.Nombre == 0 ? 0 : Math.Max(.6m, part - 1.2m)), N(-curseur));
            curseur += part;
            return vue;
        }).ToList();
        return new AnneauVue(Format.Entier(total), vues, st.TransactionsEnAttente);
    }

    private static string N(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <param name="Unites">Un repère par employé (vrai : actif) ; vide au-delà de <see cref="UnitesMax"/> employés, la jauge le remplace.</param>
public sealed record EffectifVue(string Libelle, string Actifs, string Total, IReadOnlyList<bool> Unites, int Part)
{
    public const int UnitesMax = 16;

    public static EffectifVue Depuis(StatRole r) => new(VueTableauDeBordAdmin.LibelleRole(r.Role), Format.Entier(r.Actifs), Format.Entier(r.Total),
        r.Total <= UnitesMax ? Enumerable.Range(0, r.Total).Select(i => i < r.Actifs).ToList() : [], Parts.Pourcent(r.Actifs, r.Total));
}

/// <summary>Une part de la banque, avec sa jauge.</summary>
public sealed record MesureVue(string Libelle, string Valeur, string Total, int Part);

public sealed record EncoursVue(string Devise, string Montant, string Comptes);

public static class Parts
{
    /// <summary>Part entière de 0 à 100 ; 0 et 100 sont réservés à « aucun » et « tous ».</summary>
    public static int Pourcent(int n, int total) =>
        total <= 0 || n <= 0 ? 0 : n >= total ? 100 : Math.Clamp((int)Math.Round(n * 100m / total, MidpointRounding.AwayFromZero), 1, 99);
}
