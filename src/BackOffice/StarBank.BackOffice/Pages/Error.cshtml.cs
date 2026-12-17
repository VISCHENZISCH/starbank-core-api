using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace StarBank.BackOffice.Pages;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[IgnoreAntiforgeryToken]
public class ErrorModel(ILogger<ErrorModel> journal) : PageModel
{
    public int Code { get; private set; } = 500;
    public string Reference { get; private set; } = string.Empty;

    public void OnGet(int? code) => Traiter(code);
    public void OnPost(int? code) => Traiter(code);

    private void Traiter(int? code)
    {
        Code = code ?? 500;
        Reference = Incident.Nouvelle();
        var erreur = HttpContext.Features.Get<IExceptionHandlerFeature>()?.Error;
        if (erreur is not null)
            journal.LogError(erreur, "Incident {Reference} (trace {Trace})", Reference, Activity.Current?.Id ?? HttpContext.TraceIdentifier);
    }
}

/// <summary>Référence d'incident lisible au téléphone : INC-7F3A-21.</summary>
public static class Incident
{
    public static string Nouvelle()
    {
        Span<byte> octets = stackalloc byte[3];
        System.Security.Cryptography.RandomNumberGenerator.Fill(octets);
        return $"INC-{octets[0]:X2}{octets[1]:X2}-{octets[2] % 100:00}";
    }
}
