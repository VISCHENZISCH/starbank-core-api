using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Abstractions;
using StarBank.Infrastructure.Courriels;

namespace StarBank.Api.Tests.Courriels;

/// <summary>Envoi SMTP face à un faux serveur, ouvert dans le test lui-même sur l'adresse locale, le temps d'un e-mail.</summary>
public class EnvoiCourrielSmtpTests
{
    private const string Client = "elodie@test.bj";

    private static EnvoiCourrielSmtp Envoi(int port, bool chiffrement = false) =>
        new(Options.Create(new CourrielOptions { Serveur = "127.0.0.1", Port = port, Chiffrement = chiffrement, Expediteur = "ne-pas-repondre@starbank.bj" }));

    /// <summary>Répond à un seul e-mail et rend tout ce que l'API a écrit.</summary>
    private static async Task<string> RecevoirAsync(TcpListener ecoute, string reponseDestinataire)
    {
        using var connexion = await ecoute.AcceptTcpClientAsync();
        using var lecteur = new StreamReader(connexion.GetStream(), Encoding.UTF8);
        await using var sortie = new StreamWriter(connexion.GetStream(), new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
        var recu = new StringBuilder();
        var contenu = false;
        await sortie.WriteLineAsync("220 test");
        while (await lecteur.ReadLineAsync() is { } ligne)
        {
            recu.AppendLine(ligne);
            if (contenu)
            {
                if (ligne != ".") continue;
                contenu = false;
                await sortie.WriteLineAsync("250 recu");
                continue;
            }
            var ordre = ligne.Split(' ', ':')[0].ToUpperInvariant();
            contenu = ordre == "DATA";
            await sortie.WriteLineAsync(ordre switch { "DATA" => "354 suite", "RCPT" => reponseDestinataire, "QUIT" => "221 fin", _ => "250 ok" });
            if (ordre == "QUIT") break;
        }
        return recu.ToString();
    }

    private static TcpListener Ecouter()
    {
        var ecoute = new TcpListener(IPAddress.Loopback, 0);
        ecoute.Start();
        return ecoute;
    }

    private static int Port(TcpListener ecoute) => ((IPEndPoint)ecoute.LocalEndpoint).Port;

    [Fact]
    public async Task L_e_mail_arrive_au_serveur_avec_l_expediteur_et_le_destinataire()
    {
        using var ecoute = Ecouter();
        var reception = RecevoirAsync(ecoute, "250 ok");

        await Envoi(Port(ecoute)).EnvoyerAsync(Client, "StarBank : essai", "Bonjour 123456", CancellationToken.None);

        var recu = await reception.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Contains("MAIL FROM:<ne-pas-repondre@starbank.bj>", recu);
        Assert.Contains($"RCPT TO:<{Client}>", recu);
        Assert.Contains("Subject: ", recu);
    }

    [Fact]
    public async Task Un_refus_du_serveur_donne_une_cause_sans_l_adresse_du_client()
    {
        using var ecoute = Ecouter();
        var reception = RecevoirAsync(ecoute, $"550 <{Client}> inconnu");

        var e = await Assert.ThrowsAsync<EnvoiCourrielException>(() => Envoi(Port(ecoute)).EnvoyerAsync(Client, "Sujet", "Texte", CancellationToken.None));

        Assert.Equal("Refus du serveur d'e-mails (MailboxUnavailable)", e.Cause);
        Assert.DoesNotContain(Client, e.Message);
        await reception.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Rien_ne_part_en_clair_quand_le_chiffrement_est_exige()
    {
        using var ecoute = Ecouter();
        var reception = RecevoirAsync(ecoute, "250 ok");

        await Assert.ThrowsAsync<EnvoiCourrielException>(() => Envoi(Port(ecoute), chiffrement: true).EnvoyerAsync(Client, "Sujet", "Texte", CancellationToken.None));

        Assert.DoesNotContain("RCPT", await reception.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task Un_serveur_injoignable_donne_une_cause_claire()
    {
        int port;
        using (var ecoute = Ecouter()) port = Port(ecoute);

        var e = await Assert.ThrowsAsync<EnvoiCourrielException>(() => Envoi(port).EnvoyerAsync(Client, "Sujet", "Texte", CancellationToken.None));

        Assert.Equal("Serveur d'e-mails injoignable (ConnectionRefused)", e.Cause);
    }

    [Theory]
    [InlineData("", "a@b.bj", "true", "", "Serveur")]
    [InlineData("mail.test", "pas une adresse", "true", "", "Expediteur")]
    [InlineData("mail.test", "a@b.bj", "false", "secret", "Chiffrement")]
    public async Task L_api_refuse_de_demarrer_avec_un_reglage_incomplet_ou_dangereux(
        string serveur, string expediteur, string chiffrement, string motDePasse, string attendu)
    {
        await using var usine = new UsineApi();
        usine.Configuration["Courriel:Simulation"] = "false";
        usine.Configuration["Courriel:Serveur"] = serveur;
        usine.Configuration["Courriel:Expediteur"] = expediteur;
        usine.Configuration["Courriel:Chiffrement"] = chiffrement;
        usine.Configuration["Courriel:MotDePasse"] = motDePasse;

        var e = Assert.Throws<OptionsValidationException>(() => usine.CreateClient());

        Assert.Contains(attendu, e.Message);
        if (motDePasse.Length > 0) Assert.DoesNotContain(motDePasse, e.Message);
    }
}
