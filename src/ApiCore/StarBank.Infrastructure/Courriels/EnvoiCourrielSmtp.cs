using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;
using StarBank.Application.Abstractions;

namespace StarBank.Infrastructure.Courriels;

/// <summary>Envoi par un serveur SMTP. Toute erreur devient une cause courte, sans adresse ni contenu.</summary>
public sealed class EnvoiCourrielSmtp(IOptions<CourrielOptions> options) : IEnvoiCourriel
{
    public static readonly TimeSpan DelaiMax = TimeSpan.FromSeconds(20);

    public async Task EnvoyerAsync(string adresse, string sujet, string message, CancellationToken ct)
    {
        var o = options.Value;
        if (!MailAddress.TryCreate(adresse, out var destinataire))
            throw new EnvoiCourrielException("Adresse e-mail illisible");

        using var delai = CancellationTokenSource.CreateLinkedTokenSource(ct);
        delai.CancelAfter(DelaiMax);
        using var courriel = new MailMessage(new MailAddress(o.Expediteur, o.NomExpediteur, Encoding.UTF8), destinataire)
        {
            Subject = sujet, SubjectEncoding = Encoding.UTF8, Body = message, BodyEncoding = Encoding.UTF8, IsBodyHtml = false
        };
        using var client = new SmtpClient(o.Serveur, o.Port) { EnableSsl = o.Chiffrement, UseDefaultCredentials = false };
        if (o.Utilisateur.Length > 0) client.Credentials = new NetworkCredential(o.Utilisateur, o.MotDePasse);

        try
        {
            await client.SendMailAsync(courriel, delai.Token);
        }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new EnvoiCourrielException("Aucune réponse du serveur d'e-mails dans le délai", e);
        }
        catch (SmtpException e)
        {
            throw new EnvoiCourrielException(
                e.GetBaseException() is SocketException s ? $"Serveur d'e-mails injoignable ({s.SocketErrorCode})" : $"Refus du serveur d'e-mails ({e.StatusCode})", e);
        }
    }
}
