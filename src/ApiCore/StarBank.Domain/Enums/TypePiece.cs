namespace StarBank.Domain.Enums;

/// <summary>Pièce d'identité d'un client. Les nouvelles valeurs vont à la fin (stockage en chaîne).</summary>
public enum TypePiece
{
    CarteIdentite,
    Passeport,
    Cip,
    CarteSejour,
    CarteConsulaire
}
