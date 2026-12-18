using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc.Formatters;
using StarBank.Api.Audit;
using StarBank.Api.Filters;
using StarBank.Api.Securite;
using StarBank.Application;
using StarBank.Infrastructure;
using StarBank.Infrastructure.Persistence;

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

// Derrière nginx (api-bancaire 10.10.20.20) : récupérer l'IP cliente réelle.
// Par défaut seuls les proxys en loopback sont acceptés (nginx sur le même hôte).
builder.Services.Configure<ForwardedHeadersOptions>(options =>
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);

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
