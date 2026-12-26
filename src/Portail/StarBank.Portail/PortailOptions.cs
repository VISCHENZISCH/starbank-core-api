namespace StarBank.Portail;

public class PortailOptions
{
    public const string Section = "Portail";

    /// <summary>Données inventées, en mémoire. Interdit hors développement et tests.</summary>
    public bool Demo { get; set; }

    /// <summary>Clé (base64, 32 octets) des empreintes de codes d'activation, partagée avec l'API et réservée au portail.</summary>
    public string? CleCodes { get; set; }

    /// <summary>Dossier des clés qui chiffrent les secrets de double authentification. Le perdre oblige chaque client à se réactiver.</summary>
    public string? DossierCles { get; set; }

    /// <summary>Adresses dont l'en-tête X-Forwarded-For est cru (server-web).</summary>
    public string[] ProxysDeConfiance { get; set; } = [];

    /// <summary>Connexions, activations et codes acceptés par minute et par adresse.</summary>
    public int EssaisParMinute { get; set; } = 10;

    /// <summary>Demandes d'ouverture acceptées par heure et par adresse.</summary>
    public int DemandesParHeure { get; set; } = 10;

    public byte[]? CleOctets()
    {
        var tampon = new byte[64];
        return CleCodes is not null && Convert.TryFromBase64String(CleCodes, tampon, out var n) && n >= 32 ? tampon[..n] : null;
    }
}
