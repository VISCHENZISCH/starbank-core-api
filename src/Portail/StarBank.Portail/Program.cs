using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StarBank.Portail;
using StarBank.Portail.Bff;
using StarBank.Portail.Consultation;
using StarBank.Portail.Demandes;
using StarBank.Portail.Demo;
using StarBank.Portail.Donnees;
using StarBank.Portail.Identite;

var builder = WebApplication.CreateBuilder(args);
var reglages = builder.Configuration.GetSection(PortailOptions.Section).Get<PortailOptions>() ?? new();
var chaine = builder.Configuration.GetConnectionString("Portail");

// ---------- Réglages : un oubli arrête le démarrage au lieu d'ouvrir une faille ----------
builder.Services.AddOptions<PortailOptions>().Bind(builder.Configuration.GetSection(PortailOptions.Section))
    .Configure(o =>
    {
        if (o.Demo) o.CleCodes ??= Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    })
    .Validate(o => o.CleOctets() is not null, "Portail:CleCodes doit être une clé base64 d'au moins 32 octets.")
    .Validate(o => o.EssaisParMinute > 0, "Portail:EssaisParMinute doit être positif.")
    .Validate(o => o.Demo || !string.IsNullOrWhiteSpace(chaine), "ConnectionStrings:Portail est obligatoire.")
    .Validate(o => o.Demo || !string.IsNullOrWhiteSpace(o.DossierCles), "Portail:DossierCles est obligatoire : ces clés chiffrent la double authentification.")
    .Validate(o => !o.Demo || !builder.Environment.IsProduction(), "Portail:Demo est interdit en production.")
    .ValidateOnStart();

builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = 16 * 1024;
});

// ---------- Données ----------
var baseDemo = $"portail-{Guid.NewGuid():N}";
builder.Services.AddDbContext<PortailDbContext>(o => _ = reglages.Demo ? o.UseInMemoryDatabase(baseDemo) : o.UseNpgsql(chaine));
var cles = builder.Services.AddDataProtection().SetApplicationName("StarBank.Portail");
if (reglages.DossierCles is { Length: > 0 } dossier) cles.PersistKeysToFileSystem(new DirectoryInfo(dossier));
else if (reglages.Demo) cles.UseEphemeralDataProtectionProvider();

// ---------- Identity : mots de passe, blocage et codes à usage unique ----------
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<EmpreinteCode>();
builder.Services.AddIdentityCore<Utilisateur>(o =>
    {
        // Longueur plutôt que composition imposée.
        o.Password.RequiredLength = 12;
        o.Password.RequiredUniqueChars = 5;
        o.Password.RequireDigit = o.Password.RequireLowercase = o.Password.RequireUppercase = o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddUserStore<MagasinUtilisateurs>()
    .AddErrorDescriber<ErreursIdentite>()
    .AddTokenProvider<AuthenticatorTokenProvider<Utilisateur>>(TokenOptions.DefaultAuthenticatorProvider);
builder.Services.AddScoped<ServiceSessions>();
builder.Services.AddScoped<ServiceIdentite>();
builder.Services.AddScoped<LecteurComptes>();
builder.Services.AddScoped<ServiceDemandes>();
AuthentificationClient.Enregistrer(builder.Services);

// ---------- Web ----------
builder.Services.AjouterLimites();
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks().AddCheck<SanteBase>("db-portail");
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in reglages.ProxysDeConfiance) o.KnownProxies.Add(IPAddress.Parse(proxy));
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseProtections();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapperPortail();

if (reglages.Demo && !app.Environment.IsProduction())
{
    using var portee = app.Services.CreateScope();
    await DonneesDemo.SemerAsync(portee.ServiceProvider.GetRequiredService<PortailDbContext>(),
        portee.ServiceProvider.GetRequiredService<EmpreinteCode>(), DateTime.UtcNow);
}

app.Run();
