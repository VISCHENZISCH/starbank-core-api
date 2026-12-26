using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StarBank.Application.Abstractions;
using StarBank.Application.Audit;
using StarBank.Application.Auth;
using StarBank.Application.Employes;
using StarBank.Application.Guichet;
using StarBank.Application.Portail;
using StarBank.Infrastructure.Courriels;
using StarBank.Infrastructure.Persistence;
using StarBank.Infrastructure.Portail;
using StarBank.Infrastructure.Securite;

namespace StarBank.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("StarBank")
            ?? throw new InvalidOperationException("La chaîne de connexion 'StarBank' est manquante.");

        services.AddDbContext<StarBankDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(StarBankDbContext).Assembly.FullName)));

        services.AddScoped<IStarBankDbContext>(sp => sp.GetRequiredService<StarBankDbContext>());
        services.AddScoped<IOuvreurTransaction, OuvreurTransaction>();
        services.AddSingleton<IMotDePasseHasher, MotDePasseHasher>();

        services.AddOptions<SecondFacteurOptions>()
            .Bind(configuration.GetSection(SecondFacteurOptions.Section))
            .Validate(o => SecondFacteurOptions.CleValide(o.Cle), "SecondFacteur:Cle doit être une clé base64 de 32 octets exactement.")
            .ValidateOnStart();
        services.AddOptions<PiecesOptions>()
            .Bind(configuration.GetSection(PiecesOptions.Section))
            .Validate(o => PiecesOptions.CleValide(o.Cle), "Pieces:Cle doit être une clé base64 de 32 octets au moins.")
            .ValidateOnStart();
        services.AddSingleton<IEmpreintePiece, EmpreintePiece>();
        services.AddOptions<PortailOptions>()
            .Bind(configuration.GetSection(PortailOptions.Section))
            .Validate(o => o.CleValide(), "Portail:CleCodes doit être une clé base64 de 32 octets au moins.")
            .ValidateOnStart();
        services.AddSingleton<IEmpreinteCode, EmpreinteCode>();
        if (PortailOptions.EstRelie(configuration))
        {
            services.AddDbContext<PortailDbContext>(o => o.UseNpgsql(configuration.GetConnectionString(PortailOptions.Connexion)));
            services.AddScoped<IPortailDbContext>(sp => sp.GetRequiredService<PortailDbContext>());
            services.AddScoped<CoreSync>();
        }
        services.AddOptions<AuditOptions>()
            .Bind(configuration.GetSection(AuditOptions.Section))
            .Validate(o => AuditOptions.CleValide(o.CleEmpreinte), "Audit:CleEmpreinte doit être une clé base64 de 32 octets au moins.")
            .ValidateOnStart();
        services.AddOptions<GuichetOptions>()
            .Bind(configuration.GetSection(GuichetOptions.Section))
            .Validate(o => o.Coherentes(), "Guichet : seuil et fonds positifs ou nuls, montant minimum positif et inférieur au maximum.")
            .ValidateOnStart();
        services.AddOptions<BackOfficeOptions>()
            .Bind(configuration.GetSection(BackOfficeOptions.Section))
            .Validate(o => o.Coherente(), "BackOffice:Adresse doit être l'adresse complète du back-office, en https.")
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ISecondFacteurService, SecondFacteurService>();

        var courriel = configuration.GetSection(CourrielOptions.Section);
        services.AddOptions<CourrielOptions>()
            .Bind(courriel)
            .Validate(o => o.Coherentes(), "Courriel : Serveur, Port et Expediteur sont obligatoires (ou Simulation=true en développement).")
            .Validate(o => o.IdentifiantsProteges(), "Courriel : Utilisateur et MotDePasse demandent Chiffrement=true.")
            .ValidateOnStart();
        if (courriel.GetValue<bool>(nameof(CourrielOptions.Simulation))) services.AddSingleton<IEnvoiCourriel, EnvoiCourrielSimule>();
        else services.AddSingleton<IEnvoiCourriel, EnvoiCourrielSmtp>();

        return services;
    }
}
