namespace StarBank.Application.Abstractions;

/// <summary>Empreinte d'un numéro de pièce d'identité : le numéro lui-même n'est jamais conservé.</summary>
public interface IEmpreintePiece
{
    /// <summary>HMAC-SHA256 (hexadécimal) du numéro déjà normalisé (voir <c>Texte.NumeroPiece</c>).</summary>
    string Calculer(string numeroNormalise);

    /// <summary>Comparaison en temps constant.</summary>
    bool Correspond(string numeroNormalise, string empreinte);
}
