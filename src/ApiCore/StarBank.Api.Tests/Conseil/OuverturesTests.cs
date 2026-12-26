using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Guichet;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Conseil;

/// <summary>Demandes d'ouverture venues du site : file commune, création du client en un seul geste, refus.</summary>
public class OuverturesTests
{
    private static Task<DemandeOuverture> AjouterAsync(ContexteConseil c, string nom = "Dossou", int minutes = 0) => c.Usine.BaseAsync(async db =>
    {
        var d = new DemandeOuverture
        {
            Id = Guid.NewGuid(), Reference = $"DEM-{nom.ToUpperInvariant()}", Pays = "bj", Civilite = Civilite.Monsieur, Prenom = "Koffi", Nom = nom,
            DateNaissance = new DateOnly(1998, 5, 14), Email = "koffi@test.bj", Telephone = "2290197000000", Ville = "Cotonou",
            VersionAccords = "2026-12", RecueLe = c.Maintenant.AddMinutes(minutes)
        };
        db.DemandesOuverture.Add(d);
        await db.SaveChangesAsync();
        return d;
    });

    private static string Client(Guid demande, string type = "Particulier", string email = "koffi@test.bj") =>
        $"<NouveauClient><Nom>Dossou</Nom><Civilite>Monsieur</Civilite><Prenom>Koffi</Prenom><Type>{type}</Type><Telephone>+229 01 97 00 00 00</Telephone>"
        + (email.Length == 0 ? "" : $"<Email>{email}</Email>") + $"<Adresse>Cotonou, Fidjrossè</Adresse><DateNaissance>1998-05-14</DateNaissance>"
        + (type == "Particulier" ? "<TypePiece>Passeport</TypePiece><NumeroPiece>AB123456</NumeroPiece>" : "<Rccm>RB/COT/1</Rccm>")
        + $"<TypeComptePrincipal>{(type == "Particulier" ? "Courant" : "Professionnel")}</TypeComptePrincipal><Devise>XOF</Devise><DemandeId>{demande}</DemandeId></NouveauClient>";

    private static Task<HttpResponseMessage> CreerAsync(HttpClient http, string corps, Guid? cle = null) =>
        ContexteConseil.PostAvecCleAsync(http, "api/clients", corps, cle ?? Guid.NewGuid());

    private static async Task<(HttpStatusCode, string?)> RefusAsync(HttpResponseMessage r)
    {
        var (statut, code, _) = await OutilsGuichet.RefusAsync(r);
        return (statut, code);
    }

    private static Task<DemandeOuverture> LireAsync(ContexteConseil c) => c.Usine.BaseAsync(db => db.DemandesOuverture.AsNoTracking().SingleAsync());

    [Fact]
    public async Task Tous_les_conseillers_voient_la_meme_file_et_les_autres_metiers_rien()
    {
        await using var c = await ContexteConseil.CreerAsync();
        await AjouterAsync(c, "Recente");
        var ancienne = await AjouterAsync(c, "Ancienne", -60);

        foreach (var http in new[] { c.ConseilA, c.ConseilB, c.AdminHttp })
        {
            var liste = await ContexteConseil.XmlAsync(await http.GetAsync("api/ouvertures"));
            Assert.Equal("2", liste.Element("Total")!.Value);
            Assert.Equal(["Ancienne", "Recente"], liste.Element("Demandes")!.Elements().Select(d => d.Element("Nom")!.Value));
        }
        Assert.Equal("2", (await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync("api/ouvertures/nombre"))).Element("Nombre")!.Value);
        var une = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync($"api/ouvertures/{ancienne.Id}"));
        Assert.Equal(("1998-05-14", "Monsieur"), (une.Element("DateNaissance")!.Value, une.Element("Civilite")!.Value));
        foreach (var http in new[] { c.Guichet, c.Compta })
            Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("api/ouvertures")).StatusCode);
    }

    [Fact]
    public async Task Creer_le_client_accepte_la_demande_ouvre_l_acces_et_envoie_le_code()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var demande = await AjouterAsync(c);
        var cle = Guid.NewGuid();

        var xml = await ContexteConseil.XmlAsync(await CreerAsync(c.ConseilA, Client(demande.Id), cle), HttpStatusCode.Created);

        var client = await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().Include(x => x.Acces).SingleAsync());
        Assert.Equal((c.A.Id, Civilite.Monsieur, EtatAcces.Actif), (client.ConseillerId, client.Civilite, client.Acces!.Etat));
        var traitee = await LireAsync(c);
        Assert.Equal((StatutOuverture.Acceptee, client.Id, c.A.Id), (traitee.Statut, traitee.ClientId, traitee.TraiteeParId));
        // Les données personnelles vivent maintenant dans la fiche ; la preuve des accords reste.
        Assert.Equal(("", "", "", null, null, "2026-12"), (traitee.Nom, traitee.Email, traitee.Telephone, traitee.DateNaissance, traitee.Civilite, traitee.VersionAccords));
        var (adresse, _, message) = Assert.Single(await c.CourrielsPartisAsync());
        Assert.Equal("koffi@test.bj", adresse);
        Assert.Contains(xml.Element("NumeroClient")!.Value, message);
        Assert.Contains((await c.JournalAsync()), l => l.Action == "POST api/clients" && l.Ressource.Contains(demande.Reference) && l.ClientId == client.Id);

        // Le même envoi rend le même client ; un autre conseiller arrive trop tard.
        Assert.Equal(HttpStatusCode.OK, (await CreerAsync(c.ConseilA, Client(demande.Id), cle)).StatusCode);
        Assert.Equal((HttpStatusCode.Conflict, "DemandeDejaTraitee"), await RefusAsync(await CreerAsync(c.ConseilB, Client(demande.Id))));
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.GetAsync($"api/ouvertures/{demande.Id}")).StatusCode);
        Assert.Single(await c.CourrielsPartisAsync());
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.Clients.CountAsync()));
    }

    [Fact]
    public async Task Une_creation_impossible_laisse_la_demande_en_attente()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var demande = await AjouterAsync(c);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "CourrielManquant"), await RefusAsync(await CreerAsync(c.ConseilA, Client(demande.Id, email: ""))));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "DemandeParticulier"), await RefusAsync(await CreerAsync(c.ConseilA, Client(demande.Id, "Professionnel"))));
        Assert.Equal(HttpStatusCode.NotFound, (await CreerAsync(c.ConseilA, Client(Guid.NewGuid()))).StatusCode);
        await c.AjouterClientAsync(c.B, "Koffi", "Dossou", email: "koffi@test.bj");
        Assert.Equal((HttpStatusCode.Conflict, "Doublon"), await RefusAsync(await CreerAsync(c.ConseilA, Client(demande.Id))));

        Assert.Equal((StatutOuverture.EnAttente, "Dossou"), ((await LireAsync(c)).Statut, (await LireAsync(c)).Nom));
        Assert.Empty(await c.CourrielsPartisAsync());
    }

    [Fact]
    public async Task Refuser_efface_les_donnees_et_previent_le_demandeur_sans_donner_le_motif()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var demande = await AjouterAsync(c);
        const string motif = "Le demandeur n'a pas présenté sa pièce.";
        var url = $"api/ouvertures/{demande.Id}/refus";

        Assert.Equal(HttpStatusCode.BadRequest, (await c.ConseilA.PostAsync(url, ContexteConseil.Decision("court"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.ConseilA.PostAsync(url, ContexteConseil.Decision(motif))).StatusCode);

        var traitee = await LireAsync(c);
        Assert.Equal((StatutOuverture.Refusee, motif, "", ""), (traitee.Statut, traitee.Motif, traitee.Nom, traitee.Email));
        var (adresse, _, message) = Assert.Single(await c.CourrielsPartisAsync());
        Assert.Equal("koffi@test.bj", adresse);
        Assert.DoesNotContain(motif, message);
        var trace = (await c.JournalAsync()).Single(l => l.Action.EndsWith("/refus") && l.Resultat == "204");
        Assert.True(trace.Sensible);
        Assert.Equal(motif, trace.Motif);
        Assert.Contains(demande.Reference, trace.Ressource);
        Assert.Equal((HttpStatusCode.Conflict, "DemandeDejaTraitee"), await RefusAsync(await c.ConseilB.PostAsync(url, ContexteConseil.Decision())));
    }
}
