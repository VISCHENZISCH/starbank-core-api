using System.Text;

namespace StarBank.BackOffice.Commun.Formatage;

/// <summary>
/// Exports CSV lus dans Excel en français : séparateur « ; », fin de ligne CRLF, BOM UTF-8 pour les accents.
/// Une cellule qui commence par = + - @ (ou tabulation, retour) est préfixée d'une apostrophe :
/// elle ne peut pas devenir une formule (injection CSV).
/// </summary>
public static class ExportCsv
{
    public static byte[] Fichier(IEnumerable<string> enTetes, IEnumerable<IEnumerable<string>> lignes)
    {
        var sb = new StringBuilder();
        sb.AppendJoin(';', enTetes.Select(Cellule)).Append("\r\n");
        foreach (var ligne in lignes)
            sb.AppendJoin(';', ligne.Select(Cellule)).Append("\r\n");
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    public static string Cellule(string valeur)
    {
        var v = valeur.Length > 0 && "=+-@\t\r".Contains(valeur[0]) ? "'" + valeur : valeur;
        return v.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }
}
