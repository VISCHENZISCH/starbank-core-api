using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Administration;

/// <summary>Outils communs aux tests de sessions, d'audit et de paramètres.</summary>
internal static class BaseAdministration
{
    public const string EnTeteAdresse = "X-Test-Remote";

    /// <summary>Fixe Connection.RemoteIpAddress (TestServer n'en fournit pas) quand l'en-tête de test est présent.</summary>
    private sealed class FixeAdresseDistante : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((ctx, suite) =>
            {
                if (ctx.Request.Headers.TryGetValue(EnTeteAdresse, out var v) && IPAddress.TryParse(v, out var ip))
                    ctx.Connection.RemoteIpAddress = ip;
                return suite(ctx);
            });
            next(app);
        };
    }

    public static UsineApi UsineAvecAdresses() =>
        new() { ServicesSupplementaires = s => s.AddSingleton<IStartupFilter, FixeAdresseDistante>() };

    /// <summary>Connexion complète depuis une adresse donnée (poste simulé).</summary>
    public static async Task<string> ConnexionDepuisAsync(this UsineApi usine, string login, string adresse)
    {
        var client = usine.ClientXml();
        client.DefaultRequestHeaders.Add(EnTeteAdresse, adresse);
        var r = await client.PostAsync("api/auth/connexion",
            UsineApi.Xml($"<Connexion><Login>{login}</Login><MotDePasse>{UsineApi.MotDePasse}</MotDePasse></Connexion>"));
        r.EnsureSuccessStatusCode();
        var defi = UsineApi.Valeur(await UsineApi.LireXmlAsync(r), "Jeton");
        var code = await usine.CodeValideAsync(login);
        var r2 = await client.PostAsync("api/auth/second-facteur",
            UsineApi.Xml($"<SecondFacteur><Defi>{defi}</Defi><Code>{code}</Code></SecondFacteur>"));
        r2.EnsureSuccessStatusCode();
        return UsineApi.Valeur(await UsineApi.LireXmlAsync(r2), "Jeton")!;
    }

    /// <summary>Identifiant de session (revendication sid) d'un jeton.</summary>
    public static Guid Sid(string jeton)
    {
        var charge = jeton.Split('.')[1].Replace('-', '+').Replace('_', '/');
        charge = charge.PadRight(charge.Length + (4 - charge.Length % 4) % 4, '=');
        using var doc = JsonDocument.Parse(Convert.FromBase64String(charge));
        return Guid.Parse(doc.RootElement.GetProperty("sid").GetString()!);
    }

    /// <summary>Jeton valide en tout point (même clé) mais sans la revendication sid : un jeton d'avant les sessions.</summary>
    public static string JetonSansSid(UsineApi usine, Employe employe)
    {
        var cle = Convert.ToBase64String(Encoding.UTF8.GetBytes("cle-de-test-starbank-api-32-octets-minimum!"));
        var maintenant = usine.Horloge.GetUtcNow().UtcDateTime;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "starbank-core", Audience = "starbank-core",
            IssuedAt = maintenant, NotBefore = maintenant, Expires = maintenant.AddMinutes(30),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Convert.FromBase64String(cle)), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = employe.Id.ToString(),
                ["login"] = employe.Login, ["role"] = employe.Role.ToString(),
                ["matricule"] = employe.Matricule, ["ver"] = employe.VersionJeton
            }
        });
    }

    public static async Task<HttpStatusCode> StatutMoiAsync(UsineApi usine, string jeton) =>
        (await usine.ClientXml(jeton).GetAsync("api/auth/moi")).StatusCode;

    public static Task<SessionEmploye> SessionAsync(this UsineApi usine, Guid id) =>
        usine.BaseAsync(db => db.Sessions.AsNoTracking().FirstAsync(s => s.Id == id));

    public static async Task<JournalAudit> AjouterAuditAsync(this UsineApi usine, string action, string resultat,
        string libelle, bool sensible, DateTime? le = null, Guid? employeId = null, string ressource = "/api/test",
        string adresseIp = "10.10.30.5", string recherche = "")
    {
        return await usine.BaseAsync(async db =>
        {
            var ligne = new JournalAudit
            {
                Horodatage = le ?? usine.Horloge.GetUtcNow().UtcDateTime, Action = action, Ressource = ressource,
                AdresseIp = adresseIp, Resultat = resultat, Libelle = libelle, Sensible = sensible, EmployeId = employeId,
                Recherche = string.IsNullOrEmpty(recherche) ? StarBank.Domain.Common.Texte.PourRecherche($"{action} {libelle} {ressource} {adresseIp}") : recherche
            };
            db.JournauxAudit.Add(ligne);
            await db.SaveChangesAsync();
            return ligne;
        });
    }
}
