using StarBank.BackOffice.Commun.Modules;
using System.Globalization;
using System.Net;
using StarBank.BackOffice.Commun.ApiCore;

namespace StarBank.BackOffice.Administration.ApiCore;

/// <summary>
/// Administration via l'API Core (api/admin et api/audit), en XML avec le jeton de l'administrateur.
/// Le journal est classé par l'API (libellé, « sensible », résumé de la période) : le back-office ne fait que
/// transmettre les filtres. La période se lit en heure de l'agence (UTC+1) et part en intervalle [depuis, jusqua].
/// La fermeture d'une session rend une issue (404, codes « SessionFermee » et « SessionCourante » du 422) ;
/// toute autre erreur reste une <see cref="ApiCoreException"/>.
/// </summary>
public sealed class HttpAdministrationApi(HttpClient http, TimeProvider horloge) : XmlApiClient(http), IAdministrationApi
{
    public async Task<StatistiquesAdmin> LireStatistiquesAsync(CancellationToken ct)
    {
        var x = await GetAsync<StatistiquesXml>("api/admin/statistiques", ct);
        var s = x.Securite24h;
        return new StatistiquesAdmin(
            Instant(x.GenereLe),
            x.Employes.Total, x.Employes.Actifs, x.Employes.MotDePasseProvisoire,
            x.Employes.ParRole.Select(r => new StatRole(r.Nom, r.Total, r.Actifs)).ToList(),
            x.Clients.Total, x.Clients.Actifs,
            x.Comptes.Total, x.Comptes.Bloques,
            x.Comptes.ParDevise.Select(d => new StatDevise(d.Code, d.Comptes, d.Encours)).ToList(),
            x.Transactions.EnAttente, x.Transactions.Validees, x.Transactions.Rejetees, x.Transactions.Executees,
            x.Transactions.SaisiesAujourdhui, x.SessionsOuvertes,
            new Securite24h(s.ConnexionsReussies, s.ConnexionsEchouees, s.JetonsRefuses, s.AccesInterdits, s.LimitesAtteintes, s.ErreursServeur));
    }

    public async Task<IReadOnlyList<SessionOuverte>> ListerSessionsAsync(CancellationToken ct)
    {
        var x = await GetAsync<SessionsXml>("api/admin/sessions", ct);
        return x.Elements
            .Select(s => new SessionOuverte(s.Id, s.EmployeId, s.Login, s.Role, s.AdresseIp, Instant(s.OuverteLe), Instant(s.DerniereActivite), Instant(s.ExpireLe), s.Courante))
            .OrderByDescending(s => s.DerniereActivite)
            .ToList();
    }

    public async Task<IssueFermetureSession> FermerSessionAsync(Guid id, CancellationToken ct)
    {
        try
        {
            await PostSansReponseAsync<object>($"api/admin/sessions/{id}/fermer", null, ct);
            return IssueFermetureSession.Fermee;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound)
        {
            return IssueFermetureSession.Introuvable;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.UnprocessableEntity && CodeRefus(e) == "SessionFermee")
        {
            return IssueFermetureSession.DejaFermee;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.UnprocessableEntity && CodeRefus(e) == "SessionCourante")
        {
            return IssueFermetureSession.SessionCourante;
        }
        // Tout autre refus reste une ApiCoreException.
    }

    public async Task<IssueRevocationSessions> RevoquerSessionsAsync(Guid employeId, CancellationToken ct)
    {
        try
        {
            // La réponse (l'employé) n'est pas utile à l'écran.
            await PostSansReponseAsync<object>($"api/admin/employes/{employeId}/revoquer-sessions", null, ct);
            return IssueRevocationSessions.Faite;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound)
        {
            return IssueRevocationSessions.Introuvable;
        }
    }

    private static string? CodeRefus(ApiCoreException e) => e.Probleme?.Extensions.GetValueOrDefault("code");

    public async Task<EchecsConnexion> ListerEchecsConnexionAsync(DateTimeOffset depuis, CancellationToken ct)
    {
        var x = await GetAsync<EchecsConnexionXml>($"api/admin/securite/echecs-connexion?depuis={Iso(depuis)}", ct);
        return new EchecsConnexion(
            x.TotalEchecs, x.TotalBloquees,
            x.ParLogin.Select(l => new EchecParLogin(l.Login, l.LoginExistant, l.Echecs, Instant(l.DerniereTentative))).ToList(),
            x.ParAdresseIp.Select(a => new EchecParAdresse(a.AdresseIp, a.Echecs, a.Bloquees, a.LoginsDistincts, Instant(a.DerniereTentative))).ToList());
    }

    public async Task<PageAudit> RechercherAuditAsync(RechercheAudit recherche, CancellationToken ct)
    {
        var maintenant = horloge.GetUtcNow();
        var taille = Math.Clamp(recherche.Taille, 1, IAdministrationApi.TailleMaxPageAudit);
        var page = await LirePageAsync(recherche, maintenant, Math.Max(1, recherche.Page), taille, ct);

        // Page demandée au-delà de la dernière : on rend la dernière (comme la version factice).
        var pages = Math.Max(1, (int)Math.Ceiling(page.Total / (double)taille));
        if (page.Elements.Count == 0 && page.Total > 0 && page.Page > pages)
            page = await LirePageAsync(recherche, maintenant, pages, taille, ct);

        var r = page.Resume;
        return new PageAudit(page.Elements.Select(Convertir).ToList(), page.Total, page.Page, page.Taille,
            new ResumeAudit(r.Evenements, r.Sensibles, r.Refuses, r.Employes));
    }

    /// <summary>Parcourt les pages de 500 entrées jusqu'à la fin ou jusqu'à <see cref="IAdministrationApi.ExportMaximum"/>.</summary>
    public async Task<IReadOnlyList<EntreeAudit>> ExporterAuditAsync(RechercheAudit recherche, CancellationToken ct)
    {
        var maintenant = horloge.GetUtcNow();
        var taille = IAdministrationApi.TailleMaxPageAudit;
        var entrees = new List<EntreeAudit>();
        for (var numero = 1; entrees.Count < IAdministrationApi.ExportMaximum; numero++)
        {
            var page = await LirePageAsync(recherche, maintenant, numero, taille, ct);
            entrees.AddRange(page.Elements.Select(Convertir));
            if (page.Elements.Count == 0 || numero * taille >= page.Total) break;
        }
        return entrees.Take(IAdministrationApi.ExportMaximum).ToList();
    }

    private Task<JournalAuditXml> LirePageAsync(RechercheAudit r, DateTimeOffset maintenant, int page, int taille, CancellationToken ct)
    {
        var p = new List<string>
        {
            "depuis=" + Iso(PeriodesAudit.Debut(r.Periode, maintenant)),
            "jusqua=" + Iso(maintenant),
        };
        if (!string.IsNullOrWhiteSpace(r.Texte)) p.Add("q=" + Uri.EscapeDataString(r.Texte.Trim()));
        if (r.Filtre == FiltreAudit.Sensibles) p.Add("sensible=true");
        if (r.Filtre == FiltreAudit.Refuses) p.Add("famille=refus");
        p.Add("page=" + page.ToString(CultureInfo.InvariantCulture));
        p.Add("taille=" + taille.ToString(CultureInfo.InvariantCulture));
        return GetAsync<JournalAuditXml>("api/audit?" + string.Join('&', p), ct);
    }

    public async Task<IReadOnlyList<ParametreBanque>> LireParametresAsync(CancellationToken ct)
    {
        var x = await GetAsync<ParametresXml>("api/admin/parametres", ct);
        return x.Elements.Select(p => new ParametreBanque(p.Categorie, p.Cle, p.Libelle, p.Valeur, OrigineParametre.ApiCore, p.Description, p.Source)).ToList();
    }

    // ---------- Conversions ----------

    private static string Iso(DateTimeOffset d) => Uri.EscapeDataString(d.ToString("o", CultureInfo.InvariantCulture));

    /// <summary>Les dates de l'API sont en UTC ; sans indication de fuseau, on les lit comme telles.</summary>
    private static DateTimeOffset Instant(DateTime d) =>
        new(d.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : d.ToUniversalTime(), TimeSpan.Zero);

    private static EntreeAudit Convertir(EntreeAuditXml e) => new(
        e.Id, Instant(e.Horodatage), string.IsNullOrWhiteSpace(e.Login) ? null : e.Login, e.Action, e.Ressource, e.AdresseIp, e.Resultat,
        string.IsNullOrWhiteSpace(e.Libelle) ? e.Action : e.Libelle, e.Sensible);
}
