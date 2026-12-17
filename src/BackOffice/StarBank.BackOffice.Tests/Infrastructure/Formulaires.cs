using System.Text.RegularExpressions;

namespace StarBank.BackOffice.Tests.Infrastructure;

public static partial class Formulaires
{
    /// <summary>Jeton antiforgery du premier formulaire de la page (le cookie est gardé par le client).</summary>
    public static async Task<string> JetonAsync(HttpClient client, string url)
    {
        var html = await (await client.GetAsync(url)).Content.ReadAsStringAsync();
        var m = JetonRegex().Match(html);
        Assert.True(m.Success, "Jeton antiforgery introuvable dans " + url);
        return System.Net.WebUtility.HtmlDecode(m.Groups[1].Value);
    }

    public static FormUrlEncodedContent Champs(string jeton, params (string Nom, string Valeur)[] champs) =>
        new(champs.Select(c => new KeyValuePair<string, string>(c.Nom, c.Valeur))
            .Append(new KeyValuePair<string, string>("__RequestVerificationToken", jeton)));

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex JetonRegex();
}
