using System.Text;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Tests.Ossature;

public class ExportCsvTests
{
    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+33 6", "'+33 6")]
    [InlineData("-2", "'-2")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("a;b", "\"a;b\"")]
    [InlineData("Texte; avec \"guillemets\"", "\"Texte; avec \"\"guillemets\"\"\"")]
    [InlineData("Ligne 1\nLigne 2", "\"Ligne 1\nLigne 2\"")]
    [InlineData("Akpédjé Houénou", "Akpédjé Houénou")]
    public void Cellule_protegee(string valeur, string attendu) => Assert.Equal(attendu, ExportCsv.Cellule(valeur));

    [Fact]
    public void Fichier_avec_bom_point_virgule_et_crlf()
    {
        var octets = ExportCsv.Fichier(["Nom", "Montant"], [["Akpédjé", "=1"]]);

        Assert.Equal(Encoding.UTF8.GetPreamble(), octets[..3]);
        Assert.Equal("Nom;Montant\r\nAkpédjé;'=1\r\n", Encoding.UTF8.GetString(octets[3..]));
    }
}
