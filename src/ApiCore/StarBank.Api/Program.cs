using Microsoft.AspNetCore.Mvc.Formatters;
using StarBank.Api.Administration;
using StarBank.Api.Audit;
using StarBank.Api.Controle;
using StarBank.Api.Courriels;
using StarBank.Api.Filters;
using StarBank.Api.Portail;
using StarBank.Api.Securite;
using StarBank.Application;
using StarBank.Infrastructure;
using StarBank.Infrastructure.Persistence;
using StarBank.Infrastructure.Portail;

var builder = WebApplication.CreateBuilder(args);

// API Core interne : XML uniquement (JSON retiré en entrée comme en sortie).
builder.Services.AddControllers(options =>
{
    options.ReturnHttpNotAcceptable = true;
    options.InputFormatters.RemoveType<SystemTextJsonInputFormatter>();
    options.OutputFormatters.RemoveType<SystemTextJsonOutputFormatter>();
    options.Filters.Add<ExceptionsMetierFilter>();
})
.AddXmlSerializerFormatters();

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddAuthentificationEmployes(builder.Configuration);
builder.Services.AddSingleton<CatalogueParametres>();
builder.Services.AddHostedService<EnvoiCourrielsEnFond>();
builder.Services.AddHostedService<ControleEnFond>();
if (PortailOptions.EstRelie(builder.Configuration)) builder.Services.AddHostedService<CoreSyncEnFond>();

// Derrière nginx puis le back-office : l'adresse du poste vient de X-Forwarded-For, mais seulement
// depuis un proxy de confiance (voir Reseau:ProxysDeConfiance). Sinon le quota anti force brute serait partagé.
builder.Services.AddProxysDeConfiance(builder.Configuration);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseMiddleware<AuditMiddleware>();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

await app.Services.AmorcerAdministrateurAsync();

await app.RunAsync();
public partial class Program;
