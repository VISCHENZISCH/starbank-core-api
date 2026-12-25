using System.Net;
using StackExchange.Redis;

namespace StarBank.BackOffice.Cache;

/// <summary>Serveur Redis du cache. Sans adresse, le cache reste dans la mémoire du programme.</summary>
public class RedisOptions
{
    public const string Section = "Redis";

    /// <summary>Par exemple « 127.0.0.1:6379 ».</summary>
    public string Adresse { get; set; } = string.Empty;

    /// <summary>Vient de l'environnement ou des secrets, jamais de Git.</summary>
    public string MotDePasse { get; set; } = string.Empty;

    public bool Actif => !string.IsNullOrWhiteSpace(Adresse);

    /// <summary>La connexion n'est pas chiffrée : hors du poste lui-même, le mot de passe passerait en clair.</summary>
    public bool Locale() =>
        !Actif || (EndPointCollection.TryParse(Adresse.Trim()) is IPEndPoint ip ? IPAddress.IsLoopback(ip.Address)
            : EndPointCollection.TryParse(Adresse.Trim()) is DnsEndPoint { Host: "localhost" });

    public ConfigurationOptions Connexion()
    {
        var c = new ConfigurationOptions
        {
            ClientName = "starbank-back-office",
            AbortOnConnectFail = false, // Redis absent au démarrage : la liaison se fait dès qu'il répond
            ConnectTimeout = 2000,
            SyncTimeout = 1000,
            AsyncTimeout = 1000,
            BacklogPolicy = BacklogPolicy.FailFast // liaison coupée : le secours prend la main sans faire attendre l'employé
        };
        c.EndPoints.Add(Adresse.Trim());
        if (MotDePasse.Length > 0) c.Password = MotDePasse;
        return c;
    }
}
