namespace StarBank.BackOffice.Commun.Composants;

internal static class Html
{
    /// <summary>Encode un texte pour l'insérer dans du HTML ou un attribut entre guillemets.</summary>
    public static string E(string? texte) => System.Net.WebUtility.HtmlEncode(texte ?? string.Empty);
}
