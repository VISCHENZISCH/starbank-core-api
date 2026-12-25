using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Conseil;
using StarBank.Domain.Enums;

namespace StarBank.Api.Controllers;

/// <summary>
/// Module Conseil. Un conseiller ne voit et ne traite que son portefeuille (le sien : {id} = son identifiant, sinon 403 ; client
/// ou compte hors portefeuille : 404). L'administrateur voit tous les portefeuilles : {id} égal à son propre identifiant ou à
/// 00000000-0000-0000-0000-000000000000 pour tous les clients, ou l'identifiant d'un conseiller pour le sien.
/// Actions sans effet ou déjà faites : 409 avec l'extension « code » (AccesInexistant, AccesDejaGele, AccesDejaActif, AccesNonActif,
/// AccesExistant, DemandeEnCours, DemandeDejaTraitee). Refus métier : 422 avec « code » (CourrielManquant, CourrielRecent…).
/// </summary>
[ApiController]
[Route("api")]
[Authorize(Policy = Politiques.GestionClientele)]
public class ConseilController(ConseilService service, TableauDeBordService tableauDeBord) : ControllerBase
{
    private ActeurConseil Acteur => new(User.EmployeId(), User.IsInRole(nameof(Role.Administrateur)));

    private void Suivre(Guid clientId) => HttpContext.Items[AuditMiddleware.CleClientId] = clientId;

    // ---------- Lecture ----------

    [HttpGet("conseillers/{id:guid}/clients")]
    public Task<PortefeuilleClientsDto> Clients(
        Guid id, [FromQuery] FiltreClients filtre = FiltreClients.Tous, [FromQuery] string? q = null,
        [FromQuery] int page = 1, [FromQuery] int taille = 20, CancellationToken ct = default) =>
        service.ListerPortefeuilleAsync(Acteur.PorteeDe(id), filtre, q, page, taille, ct);

    /// <summary>Fiche du client ; la consultation est inscrite au journal de la fiche.</summary>
    [HttpGet("conseillers/{id:guid}/clients/{clientId:guid}")]
    public async Task<FicheClientDto> Fiche(Guid id, Guid clientId, CancellationToken ct)
    {
        var fiche = await service.LireFicheAsync(Acteur.PorteeDe(id), clientId, ct);
        Suivre(clientId);
        return fiche;
    }

    [HttpGet("conseillers/{id:guid}/comptes")]
    public Task<PortefeuilleComptesDto> Comptes(
        Guid id, [FromQuery] TypeCompte? type = null, [FromQuery] StatutCompteConseil? statut = null, [FromQuery] string? q = null,
        [FromQuery] int page = 1, [FromQuery] int taille = 20, CancellationToken ct = default) =>
        service.ListerComptesAsync(Acteur.PorteeDe(id), type, statut, q, page, taille, ct);

    [HttpGet("conseillers/{id:guid}/comptes/{numero}")]
    public async Task<DetailCompteDto> Compte(Guid id, string numero, CancellationToken ct)
    {
        var detail = await service.LireCompteAsync(Acteur.PorteeDe(id), numero, ct);
        Suivre(detail.Titulaire.Id);
        return detail;
    }

    /// <param name="etat">Actifs (par défaut) ou Geles.</param>
    [HttpGet("conseillers/{id:guid}/acces-en-ligne")]
    public Task<PortefeuilleAccesDto> Acces(
        Guid id, [FromQuery] FiltreAcces etat = FiltreAcces.Actifs, [FromQuery] string? q = null,
        [FromQuery] int page = 1, [FromQuery] int taille = 20, CancellationToken ct = default) =>
        service.ListerAccesAsync(Acteur.PorteeDe(id), etat, q, page, taille, ct);

    /// <summary>Pastille du menu : demandes d'accès en ligne en attente dans le portefeuille.</summary>
    [HttpGet("conseillers/{id:guid}/demandes-acces/nombre")]
    public async Task<NombreDemandesDto> NombreDemandes(Guid id, CancellationToken ct) =>
        new() { Nombre = await service.CompterDemandesAsync(Acteur.PorteeDe(id), ct) };

    /// <summary>
    /// Tableau de bord : chiffres clés de la période (Mois, Trimestre ou Annee, selon le calendrier de l'agence), série d'encours
    /// (Mensuel : 12 fins de mois ; Annuel : 5 fins d'année), tâches (demandes d'accès en ligne, dépôts à confirmer) et 10 dernières
    /// opérations du portefeuille. Pièces expirées et rendez-vous ne sont pas produits : l'API ne les connaît pas.
    /// </summary>
    [HttpGet("conseillers/{id:guid}/tableau-de-bord")]
    public Task<TableauDeBordDto> TableauDeBord(
        Guid id, [FromQuery] PeriodeTableau periode = PeriodeTableau.Mois, [FromQuery] EchelleEncours echelle = EchelleEncours.Mensuel,
        CancellationToken ct = default) =>
        tableauDeBord.LireAsync(Acteur.PorteeDe(id), periode, echelle, ct);

    // ---------- Accès en ligne ----------

    /// <summary>Gèle l'accès en ligne (motif de 20 à 500 caractères) : 200 avec le nouvel état, 409 AccesInexistant ou AccesDejaGele.</summary>
    [HttpPost("clients/{id:guid}/acces-en-ligne/gel")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public async Task<AccesEnLigneClientDto> Geler(Guid id, DecisionAccesRequest req, CancellationToken ct)
    {
        HttpContext.Items[AuditMiddleware.CleMotif] = req.Motif.Trim();
        var acces = await service.GelerAsync(Acteur.PorteeAction(), id, ct);
        Suivre(id);
        return acces;
    }

    /// <summary>Réactive un accès gelé : 200 avec le nouvel état, 409 AccesInexistant ou AccesDejaActif.</summary>
    [HttpPost("clients/{id:guid}/acces-en-ligne/reactivation")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public async Task<AccesEnLigneClientDto> Reactiver(Guid id, DecisionAccesRequest req, CancellationToken ct)
    {
        HttpContext.Items[AuditMiddleware.CleMotif] = req.Motif.Trim();
        var acces = await service.ReactiverAsync(Acteur.PorteeAction(), id, ct);
        Suivre(id);
        return acces;
    }

    /// <summary>Envoie un nouveau code d'activation par e-mail (l'ancien cesse de fonctionner) ; sans corps. 409 AccesNonActif si l'accès n'est pas actif ; 422 CourrielManquant ou CourrielRecent.</summary>
    [HttpPost("clients/{id:guid}/acces-en-ligne/nouveau-code")]
    [AuditTransactionnel]
    public async Task<NouveauCodeEnvoyeDto> NouveauCode(Guid id, CancellationToken ct)
    {
        var envoi = await service.EnvoyerNouveauCodeAsync(Acteur.PorteeAction(), id, ct);
        Suivre(id);
        return envoi;
    }

    /// <summary>Crée une demande d'accès en ligne au nom du client (canal « Agence »), sans corps : 201. 409 AccesExistant ou DemandeEnCours.</summary>
    [HttpPost("clients/{id:guid}/demandes-acces")]
    [AuditTransactionnel]
    public async Task<ActionResult<DemandeAccesCreeeDto>> CreerDemande(Guid id, CancellationToken ct)
    {
        var demande = await service.CreerDemandeAsync(Acteur.PorteeAction(), id, ct);
        Suivre(id);
        return StatusCode(StatusCodes.Status201Created, demande);
    }

    /// <summary>Active l'accès demandé : l'accès est créé et le code envoyé par e-mail. 409 DemandeDejaTraitee ou AccesExistant ; 422 CourrielManquant ou CourrielRecent.</summary>
    [HttpPost("demandes-acces/{id:guid}/activation")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public Task<DemandeTraiteeDto> Activer(Guid id, DecisionAccesRequest req, CancellationToken ct) => Traiter(id, req, true, ct);

    /// <summary>Refuse la demande. 409 DemandeDejaTraitee.</summary>
    [HttpPost("demandes-acces/{id:guid}/refus")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public Task<DemandeTraiteeDto> Refuser(Guid id, DecisionAccesRequest req, CancellationToken ct) => Traiter(id, req, false, ct);

    private async Task<DemandeTraiteeDto> Traiter(Guid id, DecisionAccesRequest req, bool activer, CancellationToken ct)
    {
        HttpContext.Items[AuditMiddleware.CleMotif] = req.Motif.Trim();
        var acteur = Acteur;
        var resultat = await service.TraiterDemandeAsync(acteur.PorteeAction(), id, activer, req.Motif, acteur.Id, ct);
        Suivre(resultat.ClientId);
        return resultat;
    }
}
