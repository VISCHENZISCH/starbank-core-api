using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Serilog;
using StarBank.BackOffice.Avatars;
using StarBank.BackOffice.Cache;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.ApiCore.Avatars;
using StarBank.BackOffice.Commun.ApiCore.TableauDeBord;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Exploitation;
using StarBank.BackOffice.Journal;
using StarBank.BackOffice.Modules;
using StarBank.BackOffice.Navigation;
using StarBank.BackOffice.Securite;

var builder = WebApplication.CreateBuilder(args);

// ---------- Journal local (Serilog, données personnelles masquées) ----------
builder.Services.AddSerilog((services, configuration) => configuration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .Enrich.With<MasquageEnricher>());

// ---------- Modules découverts au démarrage ----------
var modules = DecouverteModules.Charger();
builder.Services.AddSingleton(new CatalogueModules(modules));
foreach (var module in modules)
    module.EnregistrerServices(builder.Services, builder.Configuration);

// ---------- API Core ----------
builder.Services.AddOptions<ApiCoreOptions>()
    .Bind(builder.Configuration.GetSection(ApiCoreOptions.Section))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<JetonApiHandler>();
builder.Services.Configure<DemoOptions>(builder.Configuration.GetSection(DemoOptions.Section));
builder.Services.AjouterAuthApi(builder.Configuration);
builder.Services.AjouterClientApi<ITableauDeBordApi, HttpTableauDeBordApi, FakeTableauDeBordApi>(builder.Configuration, "TableauDeBord");
builder.Services.AjouterClientApi<IAvatarsApi, HttpAvatarsApi, FakeAvatarsApi>(builder.Configuration, "Avatars");
builder.Services.AddScoped<ServiceAvatars>();
builder.Services.AddSingleton(TimeProvider.System);
builder.AjouterCache();
builder.Services.AddSingleton<ConnexionsEnAttente>();
builder.Services.AddSingleton<ChangementsMotDePasseEnAttente>();
builder.Services.AddSingleton<StarBank.BackOffice.Commun.Securite.EssaisMotDePasse>();

// ---------- Authentification par cookie, autorisation par rôle ----------
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "__Host-starbank";
        o.Cookie.HttpOnly = true;
        o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = false;
        o.LoginPath = "/Connexion";
        o.LogoutPath = "/Deconnexion";
        o.AccessDeniedPath = "/AccesRefuse";
        o.ReturnUrlParameter = "retour";
    });
builder.Services.AddAuthorization(PoliciesBackOffice.Configurer);

builder.Services.AddAntiforgery(o =>
{
    o.Cookie.Name = "__Host-starbank-af";
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.HeaderName = "X-CSRF-TOKEN"; // requêtes htmx
});

builder.Services.Configure<PosteOptions>(builder.Configuration.GetSection(PosteOptions.Section));
builder.Services.AddSingleton<ReseauInterne>();
builder.Services.AddScoped<ConstructeurMenu>();
// Accents et caractères français rendus tels quels (les caractères HTML sensibles restent encodés).
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));
builder.Services.AjouterLimiteConnexion(builder.Configuration);

builder.Services.AddRazorPages(o =>
{
    // Chaque module protège toute sa zone avec sa policy ; le reste exige un employé connecté (policy de repli).
    foreach (var module in modules)
        o.Conventions.AuthorizeAreaFolder(module.Nom, "/", module.PolicyRequise);
    o.Conventions.AllowAnonymousToPage("/Connexion");
    o.Conventions.AllowAnonymousToPage("/ChangerMotDePasse"); // sans session : jeton provisoire côté serveur seulement
    o.Conventions.AllowAnonymousToPage("/ChoisirMotDePasse"); // sans session : le lien reçu par e-mail tient lieu de preuve
    o.Conventions.AllowAnonymousToPage("/Error");
});

// Clés des cookies, santé, garde-fous de production.
builder.AjouterMiseEnService();

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in builder.Configuration.GetSection("BackOffice:ProxysDeConfiance").Get<string[]>() ?? [])
        o.KnownProxies.Add(System.Net.IPAddress.Parse(proxy));
});

var app = builder.Build();

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}
app.UseEnTetesSecurite();
app.UseHttpsRedirection();
// Les sondes de santé qui réussissent (toutes les 30 s) ne remplissent pas le journal.
app.UseSerilogRequestLogging(o => o.GetLevel = (contexte, _, erreur) =>
    erreur is not null || contexte.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error
    : contexte.Request.Path.StartsWithSegments(MiseEnService.Sante) ? Serilog.Events.LogEventLevel.Debug
    : Serilog.Events.LogEventLevel.Information);
app.UseStatusCodePagesWithReExecute("/Error", "?code={0}");

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
// Jeton refusé par l'API Core (session fermée par un administrateur, révoquée, expirée) : déconnexion et retour à la connexion.
app.UseMiddleware<JetonRefuseMiddleware>();
app.UseAuthorization();

app.MapperSante();
app.MapStaticAssets().AllowAnonymous();
app.MapperAvatars();
app.MapRazorPages().WithStaticAssets();

app.Run();
