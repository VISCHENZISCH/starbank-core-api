using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StarBank.Application.Administration;
using StarBank.Application.Audit;
using StarBank.Application.Auth;
using StarBank.Application.Avatars;
using StarBank.Application.Clients;
using StarBank.Application.Comptes;
using StarBank.Application.Conseil;
using StarBank.Application.Controle;
using StarBank.Application.Courriels;
using StarBank.Application.Employes;
using StarBank.Application.Guichet;
using StarBank.Application.Ouvertures;
using StarBank.Application.Sessions;
using StarBank.Application.Transactions;

namespace StarBank.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<AdministrationService>();
        services.AddScoped<AuditService>();
        services.AddScoped<AuthService>();
        services.AddScoped<AvatarService>();
        services.AddScoped<EmployeService>();
        services.AddScoped<ResumeurClients>();
        services.AddScoped<MouvementsPortefeuille>();
        services.AddScoped<ConseilService>();
        services.AddScoped<FileCourriels>();
        services.AddScoped<TableauDeBordService>();
        services.AddScoped<ClientService>();
        services.AddScoped<OuvertureService>();
        services.AddScoped<PortefeuilleService>();
        services.AddScoped<CompteService>();
        services.AddScoped<TransactionService>();
        services.AddScoped<GuichetService>();
        services.AddScoped<ControleService>();
        services.AddScoped<SessionService>();
        return services;
    }
}
