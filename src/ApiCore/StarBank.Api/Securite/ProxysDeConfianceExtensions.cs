using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace StarBank.Api.Securite;

public static class ProxysDeConfianceExtensions
{
    public const string SectionProxys = "Reseau:ProxysDeConfiance";
    public const string SectionReseaux = "Reseau:ReseauxDeConfiance";

    /// <summary>
    /// Chaîne attendue en production : poste, back-office, nginx (même hôte que l'API), API : deux sauts à lire.
    /// L'en-tête X-Forwarded-For n'est cru que s'il vient du loopback ou d'une adresse listée dans
    /// <c>Reseau:ProxysDeConfiance</c> (adresses IP) ou <c>Reseau:ReseauxDeConfiance</c> (CIDR) ;
    /// de toute autre source, il est ignoré. Une adresse illisible fait échouer le démarrage.
    /// </summary>
    public static IServiceCollection AddProxysDeConfiance(this IServiceCollection services, IConfiguration configuration)
    {
        var proxys = configuration.GetSection(SectionProxys).Get<string[]>() ?? [];
        var reseaux = configuration.GetSection(SectionReseaux).Get<string[]>() ?? [];

        var adresses = proxys.Select(p => IPAddress.TryParse(p?.Trim(), out var a)
            ? a
            : throw new InvalidOperationException($"{SectionProxys} : « {p} » n'est pas une adresse IP valide.")).ToList();
        var cidrs = reseaux.Select(r => System.Net.IPNetwork.TryParse(r?.Trim(), out var n)
            ? n
            : throw new InvalidOperationException($"{SectionReseaux} : « {r} » n'est pas un réseau CIDR valide (ex. 10.10.20.0/24).")).ToList();

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 2;
            // Le loopback reste de confiance par défaut (nginx sur le même hôte, back-office de développement).
            foreach (var a in adresses) options.KnownProxies.Add(a);
            foreach (var n in cidrs) options.KnownIPNetworks.Add(n);
        });
        return services;
    }
}
