using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;
using StarBank.Api.Administration;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Administration;
using StarBank.Application.Audit;
using StarBank.Application.Employes;
using StarBank.Application.Sessions;

namespace StarBank.Api.Controllers;

/// <summary>Supervision et sécurité : réservé à l'administrateur.</summary>
[ApiController]
[Route("api/admin")]
[Authorize(Policy = Politiques.Administration)]
public class AdministrationController(
    AdministrationService service, SessionService sessions, CatalogueParametres parametres, TimeProvider horloge,
    IOptions<AuditOptions> audit) : ControllerBase
{
    /// <summary>Tableau de bord : employés, clients, encours par devise, transactions, sécurité sur 24 h.</summary>
    [HttpGet("statistiques")]
    public Task<StatistiquesDto> Statistiques(CancellationToken ct) => service.StatistiquesAsync(ct);

    /// <summary>Toutes les transactions. Filtres : statut, type, employeId, compteId, depuis, jusqua, montantMin, montantMax, page, taille.</summary>
    [HttpGet("transactions")]
    public Task<TransactionPageDto> Transactions([FromQuery] FiltreTransactions filtre, CancellationToken ct) =>
        service.RechercherTransactionsAsync(filtre, ct);

    /// <summary>Tous les comptes. Filtres : bloque, type, devise, clientId, soldeMin, soldeMax, page, taille.</summary>
    [HttpGet("comptes")]
    public Task<ComptePageDto> Comptes([FromQuery] FiltreComptes filtre, CancellationToken ct) =>
        service.RechercherComptesAsync(filtre, ct);

    /// <summary>Échecs de connexion par login et par IP (24 h par défaut). seuil = nombre minimal d'échecs affichés.</summary>
    [HttpGet("securite/echecs-connexion")]
    public Task<EchecsConnexionDto> EchecsConnexion(
        [FromQuery] DateTimeOffset? depuis, [FromQuery] int seuil = 1, CancellationToken ct = default) =>
        service.EchecsConnexionAsync(depuis, seuil, ct);

    /// <summary>Connexions réussies et refusées par jour, sur sept jours, et identifiants les plus refusés.</summary>
    [HttpGet("securite/connexions")]
    public Task<ConnexionsDto> Connexions(CancellationToken ct) => service.ConnexionsAsync(ct);

    /// <summary>Invalide tous les jetons déjà émis pour cet employé, sans le désactiver : il doit se reconnecter.</summary>
    [HttpPost("employes/{id:guid}/revoquer-sessions")]
    [AuditTransactionnel]
    public Task<EmployeDto> RevoquerSessions(Guid id, CancellationToken ct) => service.RevoquerSessionsAsync(id, ct);

    /// <summary>Sessions ouvertes (ni fermées ni expirées), les plus récemment actives d'abord ; Courante = la vôtre.</summary>
    [HttpGet("sessions")]
    public Task<SessionListeDto> Sessions(CancellationToken ct) => sessions.ListerOuvertesAsync(User.SessionId(), ct);

    /// <summary>Ferme une session : le jeton correspondant est refusé dès la requête suivante. 422 SessionFermee ou SessionCourante.</summary>
    [HttpPost("sessions/{id:guid}/fermer")]
    [AuditTransactionnel]
    public async Task<IActionResult> FermerSession(Guid id, CancellationToken ct)
    {
        await sessions.FermerAsync(id, User.SessionId(), ct);
        return NoContent();
    }

    /// <summary>Les réglages que l'API applique (guichet, jeton, second facteur, quotas, mots de passe…), sans aucun secret.</summary>
    [HttpGet("parametres")]
    public ParametresDto Parametres() => parametres.Lister();

    /// <summary>
    /// Export XML du journal d'audit (fichier téléchargé), du plus ancien au plus récent.
    /// depuis obligatoire, jusqua = maintenant par défaut, 366 jours maximum. Filtres facultatifs comme GET api/audit :
    /// q, sensible=true, famille=refus.
    /// Se termine par une empreinte HMAC-SHA256 (clé de l'API, hors base), aussi enregistrée au journal d'audit
    /// (vérifiable avec POST api/admin/audit/export/verifier).
    /// </summary>
    [HttpGet("audit/export")]
    public async Task ExporterAudit([FromQuery, BindRequired] DateTimeOffset depuis, [FromQuery] DateTimeOffset? jusqua,
        [FromQuery] string? q, [FromQuery] bool? sensible, [FromQuery] string? famille, CancellationToken ct)
    {
        // Validation avant d'écrire quoi que ce soit : une erreur ici donne encore un ProblemDetails propre.
        var entrees = service.ExporterAudit(depuis, jusqua, q, sensible, famille, out var debut, out var fin, out var filtres);

        Response.ContentType = "application/xml; charset=utf-8";
        Response.Headers.ContentDisposition =
            $"attachment; filename=\"audit-{debut:yyyyMMdd-HHmm}_{fin:yyyyMMdd-HHmm}.xml\"";

        await using var xml = XmlWriter.Create(Response.Body, new XmlWriterSettings
        {
            Async = true, Indent = true, Encoding = new UTF8Encoding(false)
        });
        await xml.WriteStartDocumentAsync();
        await xml.WriteStartElementAsync(null, "ExportAudit", null);
        using var empreinte = new EmpreinteExport(audit.Value.CleOctets());
        var genereLe = Iso(horloge.GetUtcNow().UtcDateTime);
        var generePar = User.Identity?.Name ?? "";
        empreinte.AjouterEnTete(EmpreinteExport.VersionActuelle, Iso(debut), Iso(fin), filtres, genereLe, generePar);
        await xml.WriteAttributeStringAsync(null, "Version", null, EmpreinteExport.VersionActuelle);
        await xml.WriteAttributeStringAsync(null, "Depuis", null, Iso(debut));
        await xml.WriteAttributeStringAsync(null, "Jusqua", null, Iso(fin));
        // Export filtré : les filtres sont dans le fichier et dans l'empreinte (il ne peut pas passer pour un export complet).
        if (filtres is not null) await xml.WriteAttributeStringAsync(null, "Filtres", null, filtres);
        await xml.WriteAttributeStringAsync(null, "GenereLe", null, genereLe);
        await xml.WriteAttributeStringAsync(null, "GenerePar", null, generePar);

        var nombre = 0;
        await foreach (var e in entrees.WithCancellation(ct))
        {
            empreinte.AjouterEntree(e.Id.ToString(), Iso(e.Horodatage), e.EmployeId?.ToString(), e.Login,
                e.Action, e.Ressource, e.AdresseIp, e.Resultat, e.Libelle, Booleen(e.Sensible));
            await xml.WriteStartElementAsync(null, "EntreeAudit", null);
            await Element(xml, "Id", e.Id.ToString());
            await Element(xml, "Horodatage", Iso(e.Horodatage));
            if (e.EmployeId is not null) await Element(xml, "EmployeId", e.EmployeId.Value.ToString());
            if (e.Login is not null) await Element(xml, "Login", e.Login);
            await Element(xml, "Action", e.Action);
            await Element(xml, "Ressource", e.Ressource);
            await Element(xml, "AdresseIp", e.AdresseIp);
            await Element(xml, "Resultat", e.Resultat);
            await Element(xml, "Libelle", e.Libelle);
            await Element(xml, "Sensible", Booleen(e.Sensible));
            await xml.WriteEndElementAsync();
            if (++nombre % 500 == 0) await xml.FlushAsync();
        }

        await Element(xml, "NombreEntrees", nombre.ToString(CultureInfo.InvariantCulture));

        var valeur = empreinte.Finaliser(nombre);
        await xml.WriteStartElementAsync(null, "Empreinte", null);
        await xml.WriteAttributeStringAsync(null, "Algorithme", null, empreinte.Algorithme);
        await xml.WriteStringAsync(valeur);
        await xml.WriteEndElementAsync();

        await xml.WriteEndElementAsync();
        await xml.WriteEndDocumentAsync();

        // Trace l'empreinte au journal : c'est elle qui fait foi lors d'une vérification.
        HttpContext.Items[AuditMiddleware.CleComplement] = EmpreinteExport.Marque(empreinte.Algorithme) + valeur;
    }

    /// <summary>
    /// Vérifie un fichier d'export (envoyé tel quel en corps de requête) : recalcule l'empreinte
    /// et la compare à celle du fichier et à celle enregistrée au journal lors de l'export.
    /// L'algorithme est lu dans le fichier (attribut Algorithme de l'Empreinte, à la fin) : les deux empreintes sont donc
    /// calculées au fil de la lecture, HMAC pour un export actuel, SHA-256 pour un export d'avant la clé.
    /// </summary>
    [HttpPost("audit/export/verifier")]
    [Consumes("application/xml", "text/xml")]
    [RequestSizeLimit(200 * 1024 * 1024)]
    public async Task<VerificationExportDto> VerifierExport(CancellationToken ct)
    {
        using var hmac = new EmpreinteExport(audit.Value.CleOctets());
        using var sha256 = new EmpreinteExport();
        string? empreinteFichier = null;
        string? algorithme = null;
        string? filtres = null;
        var nombre = 0;

        using var lecteur = XmlReader.Create(Request.Body, new XmlReaderSettings
        {
            Async = true, DtdProcessing = DtdProcessing.Prohibit, IgnoreWhitespace = true, IgnoreComments = true
        });
        try
        {
            await lecteur.MoveToContentAsync();
            if (lecteur.LocalName != "ExportAudit")
                throw new Domain.Exceptions.DomainException("Ce fichier n'est pas un export du journal d'audit.");
            var version = lecteur.GetAttribute("Version");
            if (!EmpreinteExport.VersionConnue(version))
                throw new Domain.Exceptions.DomainException("La version de cet export n'est pas reconnue par l'API.");
            filtres = lecteur.GetAttribute("Filtres");
            foreach (var empreinte in new[] { hmac, sha256 })
                empreinte.AjouterEnTete(version, lecteur.GetAttribute("Depuis") ?? "", lecteur.GetAttribute("Jusqua") ?? "", filtres,
                    lecteur.GetAttribute("GenereLe") ?? "", lecteur.GetAttribute("GenerePar") ?? "");
            await lecteur.ReadAsync();

            while (!lecteur.EOF)
            {
                ct.ThrowIfCancellationRequested();
                if (lecteur.NodeType != XmlNodeType.Element) { await lecteur.ReadAsync(); continue; }
                switch (lecteur.LocalName)
                {
                    case "EntreeAudit":
                        var e = (XElement)await XNode.ReadFromAsync(lecteur, ct);
                        string? V(string n) => e.Element(n)?.Value;
                        foreach (var empreinte in new[] { hmac, sha256 })
                            empreinte.AjouterEntree(V("Id") ?? "", V("Horodatage") ?? "", V("EmployeId"), V("Login"),
                                V("Action") ?? "", V("Ressource") ?? "", V("AdresseIp") ?? "", V("Resultat") ?? "",
                                V("Libelle"), V("Sensible"));
                        nombre++;
                        break;
                    case "Empreinte":
                        algorithme = lecteur.GetAttribute("Algorithme");
                        empreinteFichier = (await lecteur.ReadElementContentAsStringAsync()).Trim();
                        break;
                    default:
                        await lecteur.SkipAsync();
                        break;
                }
            }
        }
        catch (XmlException ex)
        {
            throw new Domain.Exceptions.DomainException($"Fichier XML illisible : {ex.Message}");
        }

        // Sans attribut, ou tout autre que HMAC-SHA256 : ancien export, vérifié en SHA-256 contre le journal.
        var retenue = algorithme == EmpreinteExport.AlgorithmeHmac ? hmac : sha256;
        var autre = retenue == hmac ? sha256 : hmac;
        autre.Finaliser(nombre);
        return await service.VerifierExportAsync(empreinteFichier, retenue.Finaliser(nombre), retenue.Algorithme, nombre, ct, filtres);
    }

    private static string Booleen(bool v) => v ? "true" : "false";

    private static string Iso(DateTime d) => d.ToString("o", CultureInfo.InvariantCulture);

    private static Task Element(XmlWriter xml, string nom, string valeur) =>
        xml.WriteElementStringAsync(null, nom, null, valeur);
}
