using System.Globalization;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Guichet.ApiCore;

namespace StarBank.BackOffice.Guichet.Operations;

public enum EtapeOperation { Compte = 1, Saisie = 2, Verification = 3, Confirmation = 4 }

public sealed record EtapeGuichetVue(int Numero, string Libelle, bool Faite, bool Courante);

public sealed record ChoixPieceVue(string Code, string Libelle, bool Choisie);

/// <summary>Un compte proposé à l'étape 1 et dans la recherche.</summary>
public sealed record CompteChoixVue(
    string Numero, string Titulaire, string Initiales, string Ligne, string Solde, bool Bloque,
    string HrefDepot, string HrefRetrait);

/// <summary>Valeurs du formulaire, telles que saisies (réaffichées en cas d'erreur).</summary>
public sealed record SaisieOperation(string? Montant, string? Piece, string? NumeroPiece, string? Motif);

/// <summary>Demande validée, prête pour l'API ; ou les erreurs par champ.</summary>
public sealed record ValidationOperation(DemandeOperation? Demande, IReadOnlyDictionary<string, string> Erreurs);

/// <summary>Fenêtre de succès, après la redirection.</summary>
public sealed record SuccesOperationVue(string Titre, bool EnAttente, string Texte);

/// <summary>Dépôt ou retrait d'espèces (pas de maquette : Ouvrir-compte.dc.html et DESIGN.md), déjà mis en forme.</summary>
public sealed class VueOperation
{
    public required SensGuichet Sens { get; init; }
    public required string CodeSens { get; init; }
    public required string Titre { get; init; }
    public required string Numero { get; init; }
    public required string Titulaire { get; init; }
    public required string Initiales { get; init; }
    public required string Ligne { get; init; }
    public required string Solde { get; init; }
    public required string PieceEnregistree { get; init; }

    /// <summary>Dépôt initial attendu, déjà mis en forme (« 150 000 F ») ; null quand rien n'est attendu.</summary>
    public string? DepotInitialAttendu { get; init; }
    public decimal? MontantAttendu { get; init; }
    public required bool Bloque { get; init; }
    public required IReadOnlyList<ChoixPieceVue> Pieces { get; init; }
    public required string RecapMontant { get; init; }
    public required string RecapSoldeApres { get; init; }
    public required string LibelleMotif { get; init; }
    public required string AideMotif { get; init; }
    public required string Confirmation { get; init; }
    public required string BoutonConfirmer { get; init; }
    public required string UrlChangerCompte { get; init; }
    public required string UrlAutreSens { get; init; }
    public required string LibelleAutreSens { get; init; }
    public bool Retrait => Sens == SensGuichet.Retrait;
    public string Url => LiensGuichet.NouvelleOperation(Sens, Numero);

    public static IReadOnlyList<EtapeGuichetVue> Etapes(EtapeOperation courante, SensGuichet sens) =>
        new[] { "Compte", sens == SensGuichet.Retrait ? "Montant et pièce" : "Montant", "Vérification", "Confirmation" }
            .Select((l, i) => new EtapeGuichetVue(i + 1, l, i + 1 < (int)courante, i + 1 == (int)courante)).ToList();

    public static string TitreOperation(SensGuichet s) => s == SensGuichet.Retrait ? "Retrait d'espèces" : "Dépôt d'espèces";

    // ---------- Pièces ----------

    private static readonly (TypePiece Type, string Code, string Libelle, string Court)[] DefinitionsPieces =
    [
        (TypePiece.CarteIdentite, "cni", "Carte d'identité", "CNI"),
        (TypePiece.Passeport, "passeport", "Passeport", "Passeport"),
        (TypePiece.Cip, "cip", "CIP", "CIP"),
        (TypePiece.CarteSejour, "sejour", "Carte de séjour", "Carte de séjour"),
        (TypePiece.CarteConsulaire, "consulaire", "Carte consulaire", "Carte consulaire"),
    ];

    public static TypePiece? LirePiece(string? code) =>
        DefinitionsPieces.Where(d => d.Code == code).Select(d => (TypePiece?)d.Type).FirstOrDefault();

    public static string CodePiece(TypePiece t) => DefinitionsPieces.First(d => d.Type == t).Code;

    /// <summary>« CNI · ••••4521 » : jamais le numéro complet (donnée personnelle).</summary>
    public static string PieceMasquee(TypePiece t, string fin) => $"{DefinitionsPieces.First(d => d.Type == t).Court} · ••••{fin}";

    /// <summary>Pièce présentée, masquée de la même façon : « Passeport · ••••2046 ».</summary>
    public static string PieceMasquee(PiecePresentee p) => PieceMasquee(p.Type, p.Numero.Length <= 4 ? p.Numero : p.Numero[^4..]);

    /// <summary>
    /// Comme l'API Core (Texte.NumeroPiece) : majuscules, sans espaces ni tirets. Le « / » est gardé, comme à l'enregistrement
    /// par le Conseil : sinon une pièce enregistrée avec un tiret ou une barre ne pourrait jamais être présentée au guichet.
    /// </summary>
    public static string NormaliserPiece(string? numero) =>
        new string((numero ?? "").Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray()).ToUpperInvariant();

    // ---------- Montant ----------

    /// <summary>« 50 000 », « 50000 F », « 50 000 » → 50 000 ; null si illisible (décimales, lettres, vide).</summary>
    public static decimal? LireMontant(string? saisie)
    {
        if (string.IsNullOrWhiteSpace(saisie)) return null;
        var t = new string(saisie.Where(c => !char.IsWhiteSpace(c) && c != '\u00A0' && c != '\u202F').ToArray());
        if (t.EndsWith('F') || t.EndsWith('f')) t = t[..^1];
        if (t.Length is 0 or > 12 || !t.All(char.IsAsciiDigit)) return null;
        return decimal.Parse(t, CultureInfo.InvariantCulture);
    }

    public static bool AuDelaDuSeuil(decimal montant) => montant > ReglesGuichet.SeuilValidation;

    // ---------- Validation ----------

    public static ValidationOperation Valider(SaisieOperation s, SensGuichet sens, CompteGuichet compte, Guid cle)
    {
        var erreurs = new Dictionary<string, string>();
        var montant = LireMontant(s.Montant);
        if (montant is null)
            erreurs[nameof(SaisieOperation.Montant)] = "Saisissez un montant en francs, sans décimales.";
        else if (montant < ReglesGuichet.MontantMinimum)
            erreurs[nameof(SaisieOperation.Montant)] = $"Le montant doit être d'au moins {Format.Francs(ReglesGuichet.MontantMinimum)}.";
        else if (montant > ReglesGuichet.MontantMaximum)
            erreurs[nameof(SaisieOperation.Montant)] = $"Au-delà de {Format.Francs(ReglesGuichet.MontantMaximum)}, l'opération passe par un virement.";
        else if (sens == SensGuichet.Retrait && montant > compte.Solde)
            erreurs[nameof(SaisieOperation.Montant)] = $"Solde insuffisant : {Format.Francs(compte.Solde)} disponibles sur {compte.Numero}.";

        PiecePresentee? piece = null;
        if (sens == SensGuichet.Retrait)
        {
            var type = LirePiece(s.Piece);
            var numero = NormaliserPiece(s.NumeroPiece);
            if (compte.Piece is null)
                erreurs[nameof(SaisieOperation.Piece)] =
                    "Aucune pièce n'est enregistrée pour ce titulaire : le retrait est impossible au guichet. Orientez le client vers son conseiller.";
            else if (type is null)
                erreurs[nameof(SaisieOperation.Piece)] = "Choisissez la pièce présentée par le client.";
            if (numero.Length < ReglesGuichet.NumeroPieceMin || numero.Length > ReglesGuichet.NumeroPieceMax
                || !numero.All(c => char.IsAsciiLetterOrDigit(c) || c == '/'))
                erreurs[nameof(SaisieOperation.NumeroPiece)] =
                    $"Saisissez le numéro de la pièce : {ReglesGuichet.NumeroPieceMin} à {ReglesGuichet.NumeroPieceMax} lettres ou chiffres.";
            else if (compte.Piece is { } enregistree && type is { } t
                     && (t != enregistree.Type || !numero.EndsWith(enregistree.Fin, StringComparison.OrdinalIgnoreCase)))
                erreurs[nameof(SaisieOperation.NumeroPiece)] =
                    $"Cette pièce ne correspond pas à celle du titulaire ({PieceMasquee(enregistree.Type, enregistree.Fin)}).";
            if (type is { } tp && numero.Length > 0) piece = new PiecePresentee(tp, numero);
        }

        var motif = string.IsNullOrWhiteSpace(s.Motif) ? null : s.Motif.Trim().ReplaceLineEndings("\n");
        if (montant is { } m && AuDelaDuSeuil(m) && (motif is null || motif.Length < ReglesGuichet.MotifMin))
            erreurs[nameof(SaisieOperation.Motif)] =
                $"Au-delà de {Format.Francs(ReglesGuichet.SeuilValidation)}, le motif est obligatoire : {ReglesGuichet.MotifMin} à {ReglesGuichet.MotifMax} caractères.";
        else if (motif is { Length: > ReglesGuichet.MotifMax })
            erreurs[nameof(SaisieOperation.Motif)] = $"Le motif ne doit pas dépasser {ReglesGuichet.MotifMax} caractères.";

        if (erreurs.Count > 0) return new ValidationOperation(null, erreurs);
        return new ValidationOperation(new DemandeOperation(cle, compte.Numero, sens, montant!.Value, motif, piece), erreurs);
    }

    // ---------- Mise en forme ----------

    public static string LigneCompte(CompteGuichet c) =>
        $"{c.Numero} · {VueCaisse.LibelleType(c.Type)}{(c.Statut == StatutCompteGuichet.Bloque ? " · bloqué" : "")}";

    public static CompteChoixVue Choix(CompteGuichet c) => new(
        c.Numero, c.Titulaire, Revendications.Initiales(c.Titulaire), LigneCompte(c), Format.Francs(c.Solde),
        c.Statut == StatutCompteGuichet.Bloque,
        LiensGuichet.NouvelleOperation(SensGuichet.Depot, c.Numero), LiensGuichet.NouvelleOperation(SensGuichet.Retrait, c.Numero));

    public static VueOperation Depuis(CompteGuichet c, SensGuichet sens, SaisieOperation s)
    {
        var retrait = sens == SensGuichet.Retrait;
        var montant = LireMontant(s.Montant);
        var pieceChoisie = LirePiece(s.Piece);
        var autre = retrait ? SensGuichet.Depot : SensGuichet.Retrait;
        return new VueOperation
        {
            Sens = sens,
            CodeSens = LiensGuichet.CodeSens(sens),
            Titre = TitreOperation(sens),
            Numero = c.Numero,
            Titulaire = c.Titulaire,
            Initiales = Revendications.Initiales(c.Titulaire),
            Ligne = LigneCompte(c),
            Solde = Format.Francs(c.Solde),
            PieceEnregistree = c.Piece is { } pe ? PieceMasquee(pe.Type, pe.Fin) : "aucune pièce enregistrée",
            Bloque = c.Statut == StatutCompteGuichet.Bloque,
            MontantAttendu = !retrait ? c.DepotInitialAttendu : null,
            DepotInitialAttendu = !retrait && c.DepotInitialAttendu is { } att ? Format.Francs(att) : null,
            Pieces = DefinitionsPieces.Select(d => new ChoixPieceVue(d.Code, d.Libelle, d.Type == pieceChoisie)).ToList(),
            RecapMontant = montant is { } m ? Format.Francs(m) : "—",
            RecapSoldeApres = montant switch
            {
                null => "—",
                { } x when AuDelaDuSeuil(x) => "inchangé jusqu'à la validation",
                { } x => Format.Francs(c.Solde + (retrait ? -x : x)),
            },
            LibelleMotif = "Motif",
            AideMotif = $"Obligatoire au-delà de {Format.Francs(ReglesGuichet.SeuilValidation)} : il est lu par la comptabilité. " +
                        $"De {ReglesGuichet.MotifMin} à {ReglesGuichet.MotifMax} caractères.",
            Confirmation = retrait
                ? "J'ai vérifié que la pièce présentée est celle du titulaire"
                : "J'ai compté les espèces devant le client",
            BoutonConfirmer = retrait ? "Confirmer le retrait" : "Confirmer le dépôt",
            UrlChangerCompte = LiensGuichet.NouvelleOperation(sens),
            UrlAutreSens = LiensGuichet.NouvelleOperation(autre, c.Numero),
            LibelleAutreSens = retrait ? "Faire un dépôt" : "Faire un retrait",
        };
    }

    /// <summary>Résumé de la demande dans la fenêtre de vérification.</summary>
    public static string ResumeVerification(DemandeOperation d) =>
        AuDelaDuSeuil(d.Montant)
            ? $"Au-delà de {Format.Francs(ReglesGuichet.SeuilValidation)} : l'opération partira en attente de validation par la comptabilité. Le solde ne changera qu'après sa décision."
            : d.Sens == SensGuichet.Retrait
                ? "Exécuté tout de suite : le compte est débité dès la confirmation, remettez ensuite les espèces."
                : "Exécuté tout de suite : le compte est crédité dès la confirmation.";

    // ---------- Succès (TempData) ----------

    public static string EcrireSucces(SensGuichet sens, string compte, ResultatOperation r, decimal montant) =>
        string.Join('|', LiensGuichet.CodeSens(sens), compte, r.Reference, r.Issue == IssueOperation.EnAttente ? "attente" : "executee",
            montant.ToString(CultureInfo.InvariantCulture), (r.NouveauSolde ?? 0m).ToString(CultureInfo.InvariantCulture));

    /// <summary>Null si la valeur ne concerne pas cette page (autre compte, autre sens) ou est illisible.</summary>
    public static SuccesOperationVue? LireSucces(string? valeur, SensGuichet sens, string compte)
    {
        if (valeur?.Split('|') is not [var code, var pour, var reference, var issue, var m, var solde]) return null;
        if (code != LiensGuichet.CodeSens(sens) || !string.Equals(pour, compte, StringComparison.OrdinalIgnoreCase)) return null;
        if (!decimal.TryParse(m, NumberStyles.Number, CultureInfo.InvariantCulture, out var montant)
            || !decimal.TryParse(solde, NumberStyles.Number, CultureInfo.InvariantCulture, out var nouveau)) return null;
        var retrait = sens == SensGuichet.Retrait;
        var nom = retrait ? "Retrait" : "Dépôt";
        if (issue == "attente")
            return new SuccesOperationVue($"{nom} en attente de validation", true,
                $"{reference} · {Format.Francs(montant)} sur {pour}, au-delà de {Format.Francs(ReglesGuichet.SeuilValidation)} : la comptabilité doit le valider. " +
                (retrait ? "Ne remettez pas les espèces avant la validation." : "Remettez au client le reçu provisoire."));
        return new SuccesOperationVue($"{nom} exécuté", false,
            $"{reference} · {Format.Francs(montant)} {(retrait ? "débités de" : "crédités sur")} {pour}. Nouveau solde : {Format.Francs(nouveau)}." +
            (retrait ? " Remettez les espèces au client." : ""));
    }

    /// <summary>Notification de la caisse après une opération (sans montant de solde).</summary>
    public static StatutPastille PastilleSucces(bool enAttente) => enAttente ? StatutPastille.Attente : StatutPastille.Ok;
}
