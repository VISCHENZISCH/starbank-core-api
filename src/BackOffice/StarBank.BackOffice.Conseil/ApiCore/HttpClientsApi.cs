using System.Globalization;
using System.Net;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Conseil.ApiCore;

/// <summary>
/// Module Conseil via l'API Core (api/conseillers, api/clients, api/comptes, api/demandes-acces), en XML avec le jeton de l'employé :
/// l'API limite un conseiller à son portefeuille (le sien : {id} = son identifiant), l'administrateur passe l'identifiant nul
/// (00000000-0000-0000-0000-000000000000) pour voir tous les portefeuilles. Dates et jours en yyyy-MM-dd.
/// Erreurs : 404 → null ou <see cref="ResultatAcces.Introuvable"/> ; 409 avec « code » → <see cref="ResultatAcces.SansEffet"/>
/// (code « Doublon » à la création : <see cref="IssueCreationClient.Doublon"/> avec le client existant) ; 422 → refus avec le « detail »
/// lisible écrit par l'API ; 400 → refus avec les messages de validation ; tout le reste reste une <see cref="ApiCoreException"/>.
/// </summary>
public sealed class HttpClientsApi(HttpClient http, TimeProvider horloge) : XmlApiClient(http), IClientsApi
{
    private const string EnTeteCle = "Idempotency-Key";

    // ---------- Lecture ----------

    public async Task<PortefeuilleClients> ListerPortefeuilleAsync(Guid conseillerId, RechercheClients recherche, CancellationToken ct)
    {
        var chemin = $"api/conseillers/{conseillerId}/clients?filtre={recherche.Filtre}{Texte(recherche.Texte)}&page={recherche.Page}&taille={recherche.Taille}";
        var xml = await GetAsync<PortefeuilleClientsXml>(chemin, ct);
        var r = xml.Resume;
        return new PortefeuilleClients(
            new ResumePortefeuille(r.Clients, r.NouveauxClientsMois, r.Encours, r.VariationEncoursMensuellePourcent,
                r.ComptesOuvertsMois, r.ComptesEpargneOuvertsMois, r.AccesEnLigneActifs, r.DemandesAccesEnAttente),
            xml.Clients.Select(Convertir).ToList(), xml.Total, xml.Page, xml.Taille);
    }

    public async Task<int> DemandesAccesEnAttenteAsync(Guid conseillerId, CancellationToken ct) =>
        (await GetAsync<NombreDemandesXml>($"api/conseillers/{conseillerId}/demandes-acces/nombre", ct)).Nombre;

    public async Task<FicheClient?> LireFicheAsync(Acteur conseiller, Guid clientId, CancellationToken ct)
    {
        var xml = await GetOuNullSi404Async<FicheClientXml>($"api/conseillers/{conseiller.Id}/clients/{clientId}", ct);
        if (xml is null) return null;
        var depuis = Jour(xml.ClientDepuis) ?? Aujourdhui();
        return new FicheClient(
            Convertir(xml.Client),
            depuis,
            Jour(xml.IdentiteVerifieeLe),
            xml.Comptes.Select(c => new CompteClient(c.Id, c.Numero, Lire<TypeCompte>(c.Type), c.Solde, Lire<StatutCompte>(c.Statut), Jour(c.OuvertLe) ?? depuis)).ToList(),
            xml.Operations.Select(Convertir).ToList(),
            new AccesEnLigneClient(Lire(xml.Acces.Etat, AccesEnLigne.SansAcces), Jour(xml.Acces.ActiveLe), Instant(xml.Acces.DerniereConnexion), xml.Acces.DoubleAuthentification),
            new CoordonneesClient(xml.Coordonnees.Telephone ?? "", xml.Coordonnees.Email ?? "", xml.Coordonnees.Adresse ?? ""),
            xml.ConseillerReferent ?? "",
            xml.Journal.Select(e => new EvenementFiche(Instant(e.Quand) ?? horloge.GetUtcNow(), e.Auteur ?? "", e.Action ?? "", e.Sensible)).ToList());
    }

    public async Task<PortefeuilleComptes> ListerComptesAsync(Guid conseillerId, RechercheComptes recherche, CancellationToken ct)
    {
        var chemin = $"api/conseillers/{conseillerId}/comptes?page={recherche.Page}&taille={recherche.Taille}{Texte(recherche.Texte)}"
                     + (recherche.Type is { } t ? $"&type={t}" : "")
                     + (recherche.Statut is { } s ? $"&statut={s}" : "");
        var xml = await GetAsync<PortefeuilleComptesXml>(chemin, ct);
        var r = xml.Resume;
        return new PortefeuilleComptes(new ResumeComptes(r.Comptes, r.Encours, r.Courants, r.Epargnes, r.Professionnels, r.Bloques),
            xml.Comptes.Select(Convertir).ToList(), xml.Total, xml.Page, xml.Taille);
    }

    public async Task<DetailCompte?> LireCompteAsync(Acteur conseiller, string numero, CancellationToken ct)
    {
        var xml = await GetOuNullSi404Async<DetailCompteXml>($"api/conseillers/{conseiller.Id}/comptes/{Uri.EscapeDataString(numero.Trim())}", ct);
        return xml is null ? null : new DetailCompte(Convertir(xml.Compte), Convertir(xml.Titulaire), xml.Operations.Select(Convertir).ToList());
    }

    public async Task<PortefeuilleAcces> ListerAccesAsync(Guid conseillerId, RechercheAcces recherche, CancellationToken ct)
    {
        var chemin = $"api/conseillers/{conseillerId}/acces-en-ligne?etat={recherche.Filtre}{Texte(recherche.Texte)}&page={recherche.Page}&taille={recherche.Taille}";
        var xml = await GetAsync<PortefeuilleAccesXml>(chemin, ct);
        return new PortefeuilleAcces(xml.Actifs, xml.Geles,
            xml.Demandes.Select(d => new DemandeAcces(d.Id, Convertir(d.Client), Instant(d.Recue) ?? horloge.GetUtcNow(), d.Canal ?? "", d.IdentiteVerifiee)).ToList(),
            xml.Acces.Select(a => new AccesResume(Convertir(a.Client), Instant(a.DerniereConnexion), a.DoubleAuthentification)).ToList(),
            xml.Total, xml.Page, xml.Taille);
    }

    // ---------- Actions ----------

    public Task<ResultatAcces> ChangerAccesEnLigneAsync(Acteur conseiller, Guid clientId, DecisionAcces decision, string motif, CancellationToken ct) =>
        ActionAsync($"api/clients/{clientId}/acces-en-ligne/{(decision == DecisionAcces.Geler ? "gel" : "reactivation")}",
            new DecisionAccesRequete { Motif = motif }, ct);

    public Task<ResultatAcces> TraiterDemandeAccesAsync(Acteur conseiller, Guid demandeId, DecisionDemande decision, string motif, CancellationToken ct) =>
        ActionAsync($"api/demandes-acces/{demandeId}/{(decision == DecisionDemande.Activer ? "activation" : "refus")}",
            new DecisionAccesRequete { Motif = motif }, ct);

    public Task<ResultatAcces> EnvoyerNouveauCodeAsync(Acteur conseiller, Guid clientId, CancellationToken ct) =>
        ActionAsync<object>($"api/clients/{clientId}/acces-en-ligne/nouveau-code", null, ct);

    public Task<ResultatAcces> ChangerBlocageCompteAsync(Acteur conseiller, Guid compteId, DecisionCompte decision, string motif, CancellationToken ct) =>
        ActionAsync($"api/comptes/{compteId}/{(decision == DecisionCompte.Bloquer ? "bloquer" : "debloquer")}",
            new DecisionAccesRequete { Motif = motif }, ct);

    public async Task<IssueDemandeAcces> CreerDemandeAccesAsync(Acteur conseiller, Guid clientId, CancellationToken ct)
    {
        try
        {
            await PostSansReponseAsync<object>($"api/clients/{clientId}/demandes-acces", null, ct);
            return IssueDemandeAcces.Creee;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound)
        {
            return IssueDemandeAcces.Introuvable;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.Conflict && Code(e) == "AccesExistant")
        {
            return IssueDemandeAcces.AccesExistant;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.Conflict && Code(e) == "DemandeEnCours")
        {
            return IssueDemandeAcces.DemandeEnCours;
        }
        // Tout autre refus reste une ApiCoreException.
    }

    /// <summary>404 : hors du portefeuille ; 409 avec code : déjà fait ou sans objet. Le corps de la réponse n'est pas utilisé.</summary>
    private async Task<ResultatAcces> ActionAsync<TCorps>(string chemin, TCorps? corps, CancellationToken ct)
    {
        try
        {
            await PostSansReponseAsync(chemin, corps, ct);
            return ResultatAcces.Fait;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound)
        {
            return ResultatAcces.Introuvable;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.Conflict && Code(e) is not null)
        {
            return ResultatAcces.SansEffet;
        }
    }

    public async Task<ResultatAcces> ModifierCoordonneesAsync(Acteur conseiller, Guid clientId, CoordonneesClient coordonnees, string motif, CancellationToken ct)
    {
        var corps = new ModificationCoordonneesRequete
        {
            Telephone = coordonnees.Telephone,
            Email = Vide(coordonnees.Email),
            Adresse = Vide(coordonnees.Adresse),
            Motif = motif,
        };
        try
        {
            await PutAsync<ModificationCoordonneesRequete, CoordonneesModifieesXml>($"api/clients/{clientId}/coordonnees", corps, ct);
            return ResultatAcces.Fait;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound)
        {
            return ResultatAcces.Introuvable;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.Conflict && Code(e) == "Doublon")
        {
            return ResultatAcces.Doublon;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.Conflict && Code(e) is not null)
        {
            return ResultatAcces.SansEffet; // CoordonneesInchangees
        }
    }

    public async Task<ResultatOuverture> OuvrirCompteAsync(Acteur conseiller, DemandeOuverture demande, CancellationToken ct)
    {
        var corps = new OuvertureCompteRequete
        {
            ClientId = demande.ClientId,
            Type = demande.Type.ToString(),
            Devise = demande.Devise,
            Intitule = demande.Intitule,
            DepotInitial = demande.DepotInitial,
            Origine = demande.Origine.ToString(),
            CompteSource = demande.Origine == OrigineDepot.Virement ? Vide(demande.CompteSource) : null,
            Justificatif = Vide(demande.Justificatif),
            Motif = demande.Motif,
        };
        try
        {
            var compte = await PostAsync<OuvertureCompteRequete, CompteCreeXml>("api/comptes", corps, ct, Cle(demande.Cle));
            return new ResultatOuverture(IssueOuverture.Ouvert, compte.NumeroCompte);
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound)
        {
            return new ResultatOuverture(IssueOuverture.Introuvable);
        }
        catch (ApiCoreException e) when (EstRefus(e))
        {
            return new ResultatOuverture(IssueOuverture.Refuse, Refus: RaisonRefus(e, "L'API Core a refusé l'ouverture du compte."));
        }
    }

    public async Task<ResultatCreationClient> CreerClientAsync(Acteur conseiller, DemandeClient demande, CancellationToken ct)
    {
        var corps = new NouveauClientRequete
        {
            Nom = demande.Nom,
            Civilite = demande.Civilite?.ToString(),
            Prenom = Vide(demande.Prenom),
            Email = Vide(demande.Email),
            Telephone = Vide(demande.Telephone),
            Adresse = Vide(demande.Adresse),
            DateNaissance = demande.DateNaissance?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Rccm = Vide(demande.Rccm),
            Type = demande.Type.ToString(),
            TypePiece = demande.Piece?.ToString(),
            NumeroPiece = demande.Piece is null ? null : Vide(demande.NumeroPiece),
            TypeComptePrincipal = demande.ComptePrincipal.ToString(),
            Devise = demande.Devise,
            DemandeId = demande.DemandeId?.ToString(),
        };
        try
        {
            var client = await PostAsync<NouveauClientRequete, ClientCreeXml>("api/clients", corps, ct, Cle(demande.Cle));
            return new ResultatCreationClient(IssueCreationClient.Cree, client.Id, client.NumeroClient, client.Comptes.FirstOrDefault()?.NumeroCompte);
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.Conflict && Code(e) == "Doublon")
        {
            return Doublon(e);
        }
        catch (ApiCoreException e) when (EstRefus(e) || demande.DemandeId is not null && (e.Statut == HttpStatusCode.NotFound || Code(e) == "DemandeDejaTraitee"))
        {
            return new ResultatCreationClient(IssueCreationClient.Refuse, Refus: RaisonRefus(e, "L'API Core a refusé la création du client."));
        }
    }

    public async Task<ResultatVirement> VirerAsync(Acteur conseiller, DemandeVirement demande, CancellationToken ct)
    {
        try
        {
            var x = await PostAsync<NouvelleTransactionRequete, TransactionCreeXml>("api/transactions", new NouvelleTransactionRequete
            {
                Type = "Virement",
                Montant = demande.Montant,
                Libelle = demande.Libelle,
                CompteSourceId = demande.CompteSourceId,
                NumeroCompteDestination = demande.NumeroDestination,
                NomBeneficiaire = demande.Beneficiaire,
                Cle = demande.Cle,
            }, ct);
            return new ResultatVirement(IssueVirement.Enregistre, x.Reference);
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound)
        {
            return new ResultatVirement(IssueVirement.Introuvable);
        }
        catch (ApiCoreException e) when (EstRefus(e))
        {
            return new ResultatVirement(IssueVirement.Refuse, Refus: RaisonRefus(e, "L'API Core a refusé le virement."));
        }
    }

    // ---------- Erreurs ----------

    private static string? Code(ApiCoreException e) => e.Probleme?.Extensions.GetValueOrDefault("code");

    /// <summary>422 (règle métier) ou 400 (champ invalide).</summary>
    private static bool EstRefus(ApiCoreException e) => e.Statut is HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest;

    /// <summary>
    /// Élément des messages de validation d'une 400 : le formateur XML d'ASP.NET Core (ValidationProblemDetails) les écrit sous
    /// « MVC-Errors », un sous-élément par champ (vérifié par un test d'intégration de l'API).
    /// </summary>
    private const string ElementErreurs = "MVC-Errors";

    /// <summary>422 : le « detail » de l'API ; 400 : les messages de validation (<see cref="ElementErreurs"/>), à défaut le titre.</summary>
    private static string RaisonRefus(ApiCoreException e, string parDefaut)
    {
        var p = e.Probleme;
        if (e.Statut == HttpStatusCode.BadRequest && p?.Extensions.GetValueOrDefault(ElementErreurs) is { Length: > 0 } messages) return messages;
        if (!string.IsNullOrWhiteSpace(p?.Detail)) return p.Detail!;
        return e.Statut == HttpStatusCode.BadRequest && !string.IsNullOrWhiteSpace(p?.Titre) ? p.Titre! : parDefaut;
    }

    private static ResultatCreationClient Doublon(ApiCoreException e)
    {
        var x = e.Probleme!.Extensions;
        string V(string nom) => x.GetValueOrDefault(nom) ?? "";
        var existant = Guid.TryParse(V("existantId"), out var id)
            ? new ClientResume(id, V("existantPrenom"), V("existantNom"), Lire(V("existantType"), TypeClient.Particulier), V("existantNumeroClient"),
                int.TryParse(V("existantNombreComptes"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0,
                decimal.TryParse(V("existantEncours"), NumberStyles.Number, CultureInfo.InvariantCulture, out var enc) ? enc : 0m,
                Lire(V("existantAcces"), AccesEnLigne.SansAcces), null)
            : null;
        return new ResultatCreationClient(IssueCreationClient.Doublon, Existant: existant, Champ: Vide(V("champ")),
            Refus: e.Probleme.Detail);
    }

    // ---------- Conversions ----------

    private static IReadOnlyDictionary<string, string> Cle(Guid cle) => new Dictionary<string, string> { [EnTeteCle] = cle.ToString() };

    private static string? Vide(string? texte) => string.IsNullOrWhiteSpace(texte) ? null : texte.Trim();

    private static string Texte(string? texte) => string.IsNullOrWhiteSpace(texte) ? "" : $"&q={Uri.EscapeDataString(texte.Trim())}";

    private DateOnly Aujourdhui() => DateOnly.FromDateTime(Format.EnAgence(horloge.GetUtcNow()).DateTime);

    private static DateOnly? Jour(string? texte) =>
        DateOnly.TryParseExact(texte?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var j) ? j : null;

    /// <summary>Les heures de l'API sont en UTC ; sans indication de fuseau, on les lit comme telles.</summary>
    private static DateTimeOffset? Instant(string? texte) =>
        DateTimeOffset.TryParse(texte, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d.ToUniversalTime() : null;

    private static T Lire<T>(string? texte) where T : struct, Enum => Lire(texte, default(T));

    private static T Lire<T>(string? texte, T parDefaut) where T : struct, Enum =>
        System.Enum.TryParse<T>(texte, out var v) && System.Enum.IsDefined(v) ? v : parDefaut;

    private static ClientResume Convertir(ClientResumeXml c) =>
        new(c.Id, c.Prenom ?? "", c.Nom, Lire(c.Type, TypeClient.Particulier), c.NumeroClient, c.NombreComptes, c.Encours,
            Lire(c.Acces, AccesEnLigne.SansAcces), Instant(c.DerniereOperation));

    private CompteResume Convertir(CompteResumeXml c) =>
        new(c.Id, c.Numero, Lire<TypeCompte>(c.Type), c.Solde, Lire<StatutCompte>(c.Statut), Jour(c.OuvertLe) ?? Aujourdhui(),
            c.ClientId, c.Titulaire ?? "", c.NumeroClient ?? "", Instant(c.DerniereOperation));

    private OperationClient Convertir(OperationClientXml o) =>
        new(o.Libelle, Instant(o.Date) ?? horloge.GetUtcNow(), o.Compte, o.Montant, Lire<SensMouvement>(o.Sens));
}
