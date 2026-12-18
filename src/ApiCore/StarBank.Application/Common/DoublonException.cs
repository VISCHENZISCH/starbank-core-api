namespace StarBank.Application.Common;

/// <summary>Une valeur qui doit être unique existe déjà (→ 409 avec l'extension « champ » : Matricule ou Login).</summary>
public class DoublonException(string champ, string message) : Exception(message)
{
    public string Champ { get; } = champ;
}
