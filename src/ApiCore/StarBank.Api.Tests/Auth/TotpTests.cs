using System.Text;
using StarBank.Infrastructure.Securite;

namespace StarBank.Api.Tests.Auth;

public class TotpTests
{
    // RFC 6238, annexe B : secret ASCII « 12345678901234567890 », SHA-1, 8 chiffres.
    private static readonly byte[] SecretRfc = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(1111111111L, "14050471")]
    [InlineData(1234567890L, "89005924")]
    [InlineData(2000000000L, "69279037")]
    [InlineData(20000000000L, "65353130")]
    public void Vecteurs_de_la_RFC_6238_a_8_chiffres(long secondes, string attendu)
    {
        var pas = Totp.Pas(DateTimeOffset.FromUnixTimeSeconds(secondes));
        Assert.Equal(attendu, Totp.Code(SecretRfc, pas, 8));
    }

    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1111111111L, "050471")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    [InlineData(20000000000L, "353130")]
    public void Vecteurs_de_la_RFC_ramenes_a_6_chiffres(long secondes, string attendu)
    {
        var pas = Totp.Pas(DateTimeOffset.FromUnixTimeSeconds(secondes));
        Assert.Equal(attendu, Totp.Code(SecretRfc, pas));
    }

    [Fact]
    public void Fenetre_de_plus_ou_moins_un_pas()
    {
        var instant = DateTimeOffset.FromUnixTimeSeconds(1111111111L);
        var pas = Totp.Pas(instant);
        Assert.Equal(pas, Totp.Verifier(SecretRfc, Totp.Code(SecretRfc, pas), instant, null));
        Assert.Equal(pas - 1, Totp.Verifier(SecretRfc, Totp.Code(SecretRfc, pas - 1), instant, null));
        Assert.Equal(pas + 1, Totp.Verifier(SecretRfc, Totp.Code(SecretRfc, pas + 1), instant, null));
        Assert.Null(Totp.Verifier(SecretRfc, Totp.Code(SecretRfc, pas - 2), instant, null));
        Assert.Null(Totp.Verifier(SecretRfc, Totp.Code(SecretRfc, pas + 2), instant, null));
    }

    [Fact]
    public void Un_pas_deja_utilise_est_refuse()
    {
        var instant = DateTimeOffset.FromUnixTimeSeconds(1111111111L);
        var pas = Totp.Pas(instant);
        Assert.Null(Totp.Verifier(SecretRfc, Totp.Code(SecretRfc, pas), instant, pas));
        Assert.Null(Totp.Verifier(SecretRfc, Totp.Code(SecretRfc, pas - 1), instant, pas));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    public void Format_invalide_refuse(string code) =>
        Assert.Null(Totp.Verifier(SecretRfc, code, DateTimeOffset.UtcNow, null));

    [Fact]
    public void Base32_aller_retour_et_vecteur_RFC_4648()
    {
        Assert.Equal("MZXW6YTBOI", Totp.VersBase32(Encoding.ASCII.GetBytes("foobar")));
        Assert.Equal("foobar", Encoding.ASCII.GetString(Totp.DepuisBase32("MZXW6YTBOI======")));
        var aleatoire = System.Security.Cryptography.RandomNumberGenerator.GetBytes(20);
        Assert.Equal(aleatoire, Totp.DepuisBase32(Totp.VersBase32(aleatoire)));
    }
}
