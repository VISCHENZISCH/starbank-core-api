using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Clients;
using StarBank.Application.Conseil;
using StarBank.Domain.Enums;

namespace StarBank.Api.Controllers;

/// <summary>
/// Clients. Création : 400 (champ invalide), 403 (autre conseiller), 409 code Doublon (extensions champ, existantId,
/// existantNumeroClient, existantPrenom, existantNom, existantType, existantNombreComptes, existantEncours, existantAcces),
/// 422 code PieceRequise, RccmRequis, ComptePrincipalIncoherent ou CleUtilisee.
/// </summary>
[ApiController]
[Route("api/clients")]
[Authorize(Policy = Politiques.ConsultationClientele)]
public class ClientsController(ClientService service) : ControllerBase
{
    private ActeurConseil Acteur => new(User.EmployeId(), User.IsInRole(nameof(Role.Administrateur)));

    /// <summary>Routes partagées : un conseiller y est limité à son portefeuille (404 hors portefeuille).</summary>
    private Portee PorteeConsultation => Portee.DeConsultation(User.EmployeId(), User.IsInRole(nameof(Role.Conseiller)));

    private void Suivre(Guid clientId) => HttpContext.Items[AuditMiddleware.CleClientId] = clientId;

    /// <summary>Une page de clients (50 par défaut, 200 au plus ; 400 au-delà), avec le total en attributs de la racine.</summary>
    [HttpGet]
    public async Task<ActionResult<ClientListeDto>> Lister(
        CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int taille = ClientService.TailleParDefaut)
    {
        if (page < 1) ModelState.AddModelError(nameof(page), "La page commence à 1.");
        if (taille is < 1 or > ClientService.TailleMax)
            ModelState.AddModelError(nameof(taille), $"La taille doit être comprise entre 1 et {ClientService.TailleMax}.");
        if (!ModelState.IsValid) return ValidationProblem();
        return await service.ListerAsync(PorteeConsultation, page, taille, ct);
    }

    /// <summary>Détail du client avec ses comptes.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ClientDto> Obtenir(Guid id, CancellationToken ct)
    {
        var client = await service.ObtenirAsync(PorteeConsultation, id, ct);
        Suivre(id);
        return client;
    }

    /// <summary>
    /// Crée le client et ouvre son compte principal : 201. Avec l'en-tête Idempotency-Key déjà vu : 200 et le client créé la première fois.
    /// Un conseiller crée dans son propre portefeuille. Avec DemandeId, la demande d'ouverture du site est acceptée en même temps :
    /// 404 si elle est inconnue, 409 DemandeDejaTraitee, 422 CourrielManquant ou DemandeParticulier.
    /// </summary>
    [HttpPost]
    [AuditTransactionnel]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public async Task<ActionResult<ClientDto>> Creer(
        NouveauClientRequest req, [FromHeader(Name = "Idempotency-Key")] Guid? cle, CancellationToken ct)
    {
        var (client, cree, demande) = await service.CreerAsync(req, Acteur, cle, ct);
        if (demande is not null) HttpContext.Items[AuditMiddleware.CleComplement] = $"demande={demande}";
        Suivre(client.Id);
        return cree ? CreatedAtAction(nameof(Obtenir), new { id = client.Id }, client) : Ok(client);
    }

    /// <summary>
    /// Modifie téléphone, e-mail et adresse d'un client du portefeuille (motif de 20 à 500 caractères) : 200 avec les champs changés.
    /// 409 CoordonneesInchangees si rien ne change, Doublon si un autre client a ce téléphone ou cet e-mail. L'audit liste les champs changés, jamais les valeurs.
    /// </summary>
    [HttpPut("{id:guid}/coordonnees")]
    [AuditTransactionnel]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public async Task<CoordonneesModifieesDto> ModifierCoordonnees(Guid id, ModifierCoordonneesRequest req, CancellationToken ct)
    {
        HttpContext.Items[AuditMiddleware.CleMotif] = req.Motif.Trim();
        var resultat = await service.ModifierCoordonneesAsync(Acteur.PorteeAction(), id, req, ct);
        HttpContext.Items[AuditMiddleware.CleComplement] = $"champs={string.Join(", ", resultat.ChampsChanges)}";
        Suivre(id);
        return resultat;
    }

    /// <summary>Renseigne la pièce d'identité d'un client existant : 204. Le numéro n'est jamais conservé ni journalisé.</summary>
    [HttpPut("{id:guid}/piece")]
    [AuditTransactionnel]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public async Task<IActionResult> DefinirPiece(Guid id, PieceClientRequest req, CancellationToken ct)
    {
        await service.DefinirPieceAsync(Acteur.PorteeAction(), id, req, ct);
        Suivre(id);
        return NoContent();
    }

    /// <summary>
    /// Modifie l'identité, le conseiller ou l'état d'un client (motif de 20 à 500 caractères) ; téléphone et e-mail passent par la route
    /// « coordonnees ». 403 si un conseiller vise un autre portefeuille ; 422 PrenomRequis pour un particulier sans prénom.
    /// </summary>
    [HttpPut("{id:guid}")]
    [AuditTransactionnel]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public async Task<ClientDto> Modifier(Guid id, ModifierClientRequest req, CancellationToken ct)
    {
        HttpContext.Items[AuditMiddleware.CleMotif] = req.Motif.Trim();
        var client = await service.ModifierAsync(Acteur.PorteeAction(), id, req, ct);
        Suivre(id);
        return client;
    }
}
