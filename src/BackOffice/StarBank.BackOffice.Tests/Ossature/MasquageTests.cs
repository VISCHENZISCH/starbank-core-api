using Serilog.Events;
using Serilog.Parsing;
using StarBank.BackOffice.Commun.Journal;
using StarBank.BackOffice.Journal;

namespace StarBank.BackOffice.Tests.Ossature;

public class MasquageTests
{
    [Theory]
    [InlineData("+229 01 97 45 45 12", "+229 01 •• •• 45 12")]
    [InlineData("0197454512", "01••••4512")]
    [InlineData("", "")]
    public void Telephone(string brut, string attendu) => Assert.Equal(attendu, Masquage.Telephone(brut));

    [Theory]
    [InlineData("a.houenou@mail.bj", "a.h•••••@mail.bj")]
    [InlineData("ab@mail.bj", "a•••••@mail.bj")]
    [InlineData("pas-une-adresse", "••••••••")]
    public void Email(string brut, string attendu) => Assert.Equal(attendu, Masquage.Email(brut));

    [Fact]
    public void Texte_libre_masque_e_mail_et_telephone()
    {
        var r = Masquage.Texte("Client joignable au +229 01 97 45 45 12 ou a.houenou@mail.bj, compte CPT-0091");
        Assert.DoesNotContain("97 45", r);
        Assert.DoesNotContain("houenou", r);
        Assert.Contains("CPT-0091", r); // les identifiants bancaires ne sont pas des données de contact
    }

    [Fact]
    public void L_enrichisseur_masque_les_proprietes_du_journal()
    {
        var evt = new LogEvent(DateTimeOffset.Now, LogEventLevel.Information, null,
            new MessageTemplateParser().Parse("Contact {Telephone} {Email} {Login}"),
            [
                new LogEventProperty("Telephone", new ScalarValue("+229 01 97 45 45 12")),
                new LogEventProperty("Email", new ScalarValue("a.houenou@mail.bj")),
                new LogEventProperty("Login", new ScalarValue("conseiller.02")),
            ]);
        new MasquageEnricher().Enrich(evt, null!);

        Assert.Equal("+229 01 •• •• 45 12", ((ScalarValue)evt.Properties["Telephone"]).Value);
        Assert.Equal("a.h•••••@mail.bj", ((ScalarValue)evt.Properties["Email"]).Value);
        Assert.Equal("conseiller.02", ((ScalarValue)evt.Properties["Login"]).Value);
    }
}
