namespace StarBank.Application.Abstractions;

/// <summary>Échec d'un envoi, avec une cause sûre à enregistrer et à journaliser : ni adresse, ni contenu de l'e-mail.</summary>
public class EnvoiCourrielException(string cause, Exception? origine = null) : Exception(cause, origine)
{
    public string Cause { get; } = cause;
}
