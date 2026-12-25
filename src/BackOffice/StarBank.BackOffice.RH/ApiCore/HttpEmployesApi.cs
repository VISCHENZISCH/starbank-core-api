using System.Net;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.RH.ApiCore;

/// <summary>
/// Comptes employés via l'API Core (api/employes), en XML avec le jeton de l'employé connecté.
/// Les refus métier (403 règle d'acteur, 422 règle de gestion) deviennent <see cref="IssueChangementEmploye.Refuse"/>
/// avec le message de l'API ; une panne ou une erreur 5xx reste une <see cref="ApiCoreException"/>.
/// </summary>
public sealed class HttpEmployesApi(HttpClient http) : XmlApiClient(http), IEmployesApi
{
    private const string EnTeteCle = "Idempotency-Key";

    public async Task<IReadOnlyList<Employe>> ListerAsync(CancellationToken ct)
    {
        var liste = await GetAsync<EmployesXml>("api/employes", ct);
        return liste.Elements.Select(Convertir).ToList();
    }

    public async Task<FicheEmploye?> LireAsync(Guid id, CancellationToken ct)
    {
        var xml = await GetOuNullSi404Async<EmployeXml>($"api/employes/{id}", ct);
        if (xml is null) return null;
        var journal = await GetAsync<JournalXml>($"api/employes/{id}/journal", ct);

        // La création figure au journal de l'API (POST api/employes, avec son auteur) comme les autres actions.
        var evenements = journal.Entrees
            .Select(Evenement)
            .OrderByDescending(e => e.Quand)
            .ToList();
        return new FicheEmploye(Convertir(xml), DateOnly.FromDateTime(Format.EnAgence(Instant(xml.CreeLe)).DateTime), evenements);
    }

    public async Task<ResultatCreationEmploye> CreerAsync(AuteurRH auteur, DemandeEmploye demande, CancellationToken ct)
    {
        var corps = new NouvelEmployeRequete
        {
            Matricule = demande.Matricule, Nom = demande.Nom, Login = demande.Login,
            Email = demande.Email, MotDePasse = demande.MotDePasseProvisoire, Role = demande.Role
        };
        try
        {
            // 201 : créé ; 200 : la clé était déjà connue, l'API renvoie le compte créé la première fois.
            var (statut, cree) = await PostAvecStatutAsync<NouvelEmployeRequete, EmployeXml>("api/employes", corps, ct,
                new Dictionary<string, string> { [EnTeteCle] = demande.Cle.ToString() });
            return new ResultatCreationEmploye(
                statut == HttpStatusCode.Created ? IssueCreationEmploye.Cree : IssueCreationEmploye.DejaCree, cree.Id);
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.Conflict && e.Probleme?.Extensions.GetValueOrDefault("champ") is { } champ)
        {
            return new ResultatCreationEmploye(IssueCreationEmploye.Doublon, Champ: champ);
        }
        catch (ApiCoreException e) when (e.EstRefusMetier)
        {
            return new ResultatCreationEmploye(IssueCreationEmploye.Refuse, Refus: e.Probleme?.Detail);
        }
    }

    public Task<ResultatChangementEmploye> ChangerEtatAsync(AuteurRH auteur, Guid id, DecisionEmploye decision, string motif, CancellationToken ct) =>
        ActionAsync($"api/employes/{id}/{(decision == DecisionEmploye.Desactiver ? "desactiver" : "reactiver")}",
            new ChangementEtatRequete { Motif = motif }, ct);

    public Task<ResultatChangementEmploye> ChangerRoleAsync(AuteurRH auteur, Guid id, string role, string motif, CancellationToken ct) =>
        ActionAsync(() => PutAsync<ChangementRoleRequete, EmployeXml>($"api/employes/{id}/role",
            new ChangementRoleRequete { Role = role, Motif = motif }, ct));

    public Task<ResultatChangementEmploye> ReinitialiserMotDePasseAsync(AuteurRH auteur, Guid id, string motDePasseProvisoire, string motif, CancellationToken ct) =>
        ActionAsync($"api/employes/{id}/reinitialiser-mot-de-passe",
            new ReinitialisationRequete { NouveauMotDePasse = motDePasseProvisoire, Motif = motif }, ct);

    public Task<ResultatChangementEmploye> ReinitialiserSecondFacteurAsync(AuteurRH auteur, Guid id, string motif, CancellationToken ct) =>
        ActionAsync($"api/employes/{id}/reinitialiser-second-facteur", new ChangementEtatRequete { Motif = motif }, ct);

    public Task<ResultatChangementEmploye> EnvoyerLienAsync(AuteurRH auteur, Guid id, string motif, CancellationToken ct) =>
        ActionAsync($"api/employes/{id}/lien-mot-de-passe", new ChangementEtatRequete { Motif = motif }, ct);

    public Task<ResultatChangementEmploye> ModifierCourrielAsync(AuteurRH auteur, Guid id, string? email, string motif, CancellationToken ct) =>
        ActionAsync(() => PutAsync<ModificationCourrielRequete, EmployeXml>($"api/employes/{id}/courriel",
            new ModificationCourrielRequete { Email = email, Motif = motif }, ct));

    private Task<ResultatChangementEmploye> ActionAsync<TCorps>(string chemin, TCorps corps, CancellationToken ct) =>
        ActionAsync(() => PostAsync<TCorps, EmployeXml>(chemin, corps, ct));

    /// <summary>Action sur un compte : 404 → Introuvable, 403/422 et 409 (devancé par une autre demande) → Refuse (message de l'API), autre erreur → exception.</summary>
    private static async Task<ResultatChangementEmploye> ActionAsync(Func<Task> envoyer)
    {
        try
        {
            await envoyer();
            return new ResultatChangementEmploye(IssueChangementEmploye.Fait);
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound)
        {
            return new ResultatChangementEmploye(IssueChangementEmploye.Introuvable);
        }
        catch (ApiCoreException e) when (e.EstRefusMetier || e.Statut == HttpStatusCode.Conflict)
        {
            return new ResultatChangementEmploye(IssueChangementEmploye.Refuse, e.Probleme?.Detail);
        }
    }

    // ---------- Conversions ----------

    /// <summary>Les dates de l'API sont en UTC ; sans indication de fuseau, on les lit comme telles.</summary>
    private static DateTimeOffset Instant(DateTime d) =>
        new(d.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : d.ToUniversalTime(), TimeSpan.Zero);

    private static Employe Convertir(EmployeXml e) => new(
        e.Id, e.Matricule, e.Nom, e.Login, e.Role, e.Actif, e.DoitChangerMotDePasse,
        e.DerniereConnexion is { } c ? Instant(c) : null,
        e.SecondFacteurBloque ? EtatSecondFacteur.Bloque : e.SecondFacteurActif ? EtatSecondFacteur.Actif : EtatSecondFacteur.AEnroler,
        string.IsNullOrWhiteSpace(e.DerniereAdresseIp) ? null : e.DerniereAdresseIp.Trim(),
        string.IsNullOrWhiteSpace(e.Email) ? null : e.Email);

    /// <summary>Libellé lisible d'une entrée du journal d'audit.</summary>
    private static EvenementEmploye Evenement(EntreeJournalXml e)
    {
        var refuse = !e.Resultat.StartsWith('2');
        var (libelle, sensible) = e.Action switch
        {
            "POST api/employes" => (e.Resultat == "200" ? "Création du compte (envoi répété)" : "Création du compte", false),
            var a when a.Contains("/desactiver") => ("Désactivation du compte", true),
            var a when a.Contains("/reactiver") => ("Réactivation du compte", false),
            var a when a.Contains("/reinitialiser-mot-de-passe") => ("Réinitialisation du mot de passe", true),
            var a when a.Contains("/lien-mot-de-passe") => ("Envoi d'un lien de mot de passe", true),
            var a when a.Contains("/courriel") => ("Modification de l'adresse e-mail", true),
            var a when a.Contains("/reinitialiser-second-facteur") => ("Réinitialisation du second facteur", true),
            var a when a.Contains("/role") => ("Changement de rôle", true),
            var a when a.Contains("api/auth/second-facteur") => ("Code du second facteur", false),
            var a when a.Contains("api/auth/choix-mot-de-passe") => ("Mot de passe choisi avec un lien", false),
            var a when a.Contains("api/auth/connexion") => ("Connexion", false),
            _ => (e.Action, false)
        };
        if (refuse) libelle += $" · refusée ({e.Resultat})";
        return new EvenementEmploye(Instant(e.Horodatage), e.Auteur, libelle, sensible && !refuse, string.IsNullOrWhiteSpace(e.Motif) ? null : e.Motif);
    }
}
