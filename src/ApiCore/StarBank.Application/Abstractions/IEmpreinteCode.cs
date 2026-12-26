namespace StarBank.Application.Abstractions;

/// <summary>Empreinte d'un code d'activation, que le portail sait vérifier : même calcul et même clé des deux côtés.</summary>
public interface IEmpreinteCode
{
    string Calculer(Guid clientId, string code);
}
