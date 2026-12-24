using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace StarBank.BackOffice.Commun.ApiCore;

/// <summary>
/// Base des clients HTTP typés : l'API Core échange uniquement en XML.
/// Le jeton de l'employé est ajouté par <see cref="JetonApiHandler"/>.
/// </summary>
public abstract class XmlApiClient(HttpClient http)
{
    private static readonly MediaTypeWithQualityHeaderValue Xml = new("application/xml");

    /// <summary>Un export se télécharge plus longtemps qu'une réponse ordinaire (le nginx de l'API coupe à la même durée).</summary>
    private static readonly TimeSpan DelaiFichier = TimeSpan.FromMinutes(5);

    protected HttpClient Http { get; } = http;

    protected Task<T> GetAsync<T>(string chemin, CancellationToken ct) =>
        EnvoyerAsync<T>(new HttpRequestMessage(HttpMethod.Get, chemin), ct);

    /// <summary>Renvoie null sur 404 (ressource inexistante) au lieu de lever.</summary>
    protected async Task<T?> GetOuNullSi404Async<T>(string chemin, CancellationToken ct) where T : class
    {
        try { return await GetAsync<T>(chemin, ct); }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound) { return null; }
    }

    protected Task<TReponse> PostAsync<TCorps, TReponse>(string chemin, TCorps? corps, CancellationToken ct,
        IReadOnlyDictionary<string, string>? enTetes = null) =>
        EnvoyerAsync<TReponse>(Requete(HttpMethod.Post, chemin, corps, enTetes), ct);

    /// <summary>POST qui rend aussi le statut de succès : 201 (créé) se distingue ainsi de 200 (déjà fait, clé d'idempotence connue).</summary>
    protected Task<(HttpStatusCode Statut, TReponse Corps)> PostAvecStatutAsync<TCorps, TReponse>(string chemin, TCorps? corps,
        CancellationToken ct, IReadOnlyDictionary<string, string>? enTetes = null) =>
        EnvoyerAvecStatutAsync<TReponse>(Requete(HttpMethod.Post, chemin, corps, enTetes), ct, lireCorps: true);

    /// <summary>POST dont la réponse n'a pas de corps utile (204, ou corps ignoré).</summary>
    protected Task PostSansReponseAsync<TCorps>(string chemin, TCorps? corps, CancellationToken ct,
        IReadOnlyDictionary<string, string>? enTetes = null) =>
        EnvoyerAsync<object?>(Requete(HttpMethod.Post, chemin, corps, enTetes), ct, lireCorps: false);

    protected Task<TReponse> PutAsync<TCorps, TReponse>(string chemin, TCorps corps, CancellationToken ct) =>
        EnvoyerAsync<TReponse>(Requete(HttpMethod.Put, chemin, corps, null), ct);

    private static HttpRequestMessage Requete<TCorps>(HttpMethod methode, string chemin, TCorps? corps,
        IReadOnlyDictionary<string, string>? enTetes)
    {
        var requete = new HttpRequestMessage(methode, chemin);
        if (corps is not null) requete.Content = Serialiser(corps);
        foreach (var (nom, valeur) in enTetes ?? new Dictionary<string, string>())
            requete.Headers.TryAddWithoutValidation(nom, valeur);
        return requete;
    }

    /// <summary>Renvoie null sur 401 (identifiants refusés) au lieu de lever.</summary>
    protected async Task<TReponse?> PostOuNullSi401Async<TCorps, TReponse>(string chemin, TCorps corps, CancellationToken ct)
        where TReponse : class
    {
        try { return await PostAsync<TCorps, TReponse>(chemin, corps, ct); }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.Unauthorized) { return null; }
    }

    private async Task<T> EnvoyerAsync<T>(HttpRequestMessage requete, CancellationToken ct, bool lireCorps = true) =>
        (await EnvoyerAvecStatutAsync<T>(requete, ct, lireCorps)).Corps;

    private Task<(HttpStatusCode Statut, T Corps)> EnvoyerAvecStatutAsync<T>(HttpRequestMessage requete, CancellationToken ct, bool lireCorps) =>
        ExecuterAsync(requete, ct, async (reponse, limite) =>
        {
            if (!lireCorps) return (reponse.StatusCode, default(T)!);
            // Corps reçu en entier d'abord : une coupure du réseau se distingue ainsi d'un XML illisible.
            using var tampon = new MemoryStream();
            await reponse.Content.CopyToAsync(tampon, limite);
            tampon.Position = 0;
            return (reponse.StatusCode, Lire<T>(tampon));
        });

    /// <summary>Un corps vide, tronqué, en HTML (page d'erreur d'un proxy) ou d'un autre contrat devient une <see cref="ApiCoreException"/> 502.</summary>
    private static T Lire<T>(Stream flux)
    {
        try
        {
            using var lecteur = XmlReader.Create(flux, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return (T)new XmlSerializer(typeof(T)).Deserialize(lecteur)!;
        }
        catch (Exception e) when (e is InvalidOperationException or XmlException)
        {
            throw new ApiCoreException(HttpStatusCode.BadGateway, $"La réponse de l'API Core est illisible ({typeof(T).Name} attendu).", e);
        }
    }

    /// <summary>
    /// GET dont la réponse est un fichier à livrer tel quel (octets inchangés : une empreinte ne se refait pas).
    /// Au-delà de <paramref name="octetsMax"/>, l'export est refusé plutôt que chargé en mémoire.
    /// </summary>
    protected Task<(byte[] Contenu, string? NomFichier)> GetFichierAsync(string chemin, long octetsMax, CancellationToken ct) =>
        ExecuterAsync(new HttpRequestMessage(HttpMethod.Get, chemin), ct, async (reponse, limite) =>
        {
            if (reponse.Content.Headers.ContentLength > octetsMax)
                throw new ApiCoreException(reponse.StatusCode, "Le fichier renvoyé par l'API Core dépasse la taille admise.");
            await using var flux = await reponse.Content.ReadAsStreamAsync(limite);
            using var tampon = new MemoryStream();
            var bloc = new byte[81_920];
            int lus;
            while ((lus = await flux.ReadAsync(bloc, limite)) > 0)
            {
                if (tampon.Length + lus > octetsMax)
                    throw new ApiCoreException(reponse.StatusCode, "Le fichier renvoyé par l'API Core dépasse la taille admise.");
                tampon.Write(bloc, 0, lus);
            }
            var disposition = reponse.Content.Headers.ContentDisposition;
            return (tampon.ToArray(), (disposition?.FileNameStar ?? disposition?.FileName)?.Trim('"'));
        }, DelaiFichier);

    /// <summary>POST d'un fichier XML envoyé tel quel en corps de requête (octets inchangés), réponse lue en XML.</summary>
    protected Task<TReponse> PostFichierXmlAsync<TReponse>(string chemin, byte[] contenu, CancellationToken ct)
    {
        var requete = new HttpRequestMessage(HttpMethod.Post, chemin) { Content = new ByteArrayContent(contenu) };
        requete.Content.Headers.ContentType = new MediaTypeHeaderValue("application/xml");
        return EnvoyerAsync<TReponse>(requete, ct);
    }

    /// <summary>
    /// Envoie la requête et lit la réponse. Tout échec technique devient une <see cref="ApiCoreException"/>, que les pages savent
    /// afficher : réseau, certificat, délai (y compris pendant la lecture du corps, que HttpClient.Timeout ne couvre pas),
    /// réponse coupée ou illisible. Seule l'annulation par l'appelant (l'employé a quitté la page) reste une annulation.
    /// </summary>
    private async Task<T> ExecuterAsync<T>(HttpRequestMessage requete, CancellationToken ct,
        Func<HttpResponseMessage, CancellationToken, Task<T>> lire, TimeSpan? delaiLecture = null)
    {
        requete.Headers.Accept.Add(Xml);
        try
        {
            using var reponse = await Http.SendAsync(requete, HttpCompletionOption.ResponseHeadersRead, ct);
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(delaiLecture ?? Http.Timeout);
            if (!reponse.IsSuccessStatusCode)
                throw new ApiCoreException(reponse.StatusCode, $"L'API Core a répondu {(int)reponse.StatusCode}.",
                    probleme: await LireProblemeAsync(reponse, limite.Token));
            return await lire(reponse, limite.Token);
        }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new ApiCoreException(null, "L'API Core n'a pas répondu à temps.", e);
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            throw new ApiCoreException(null, "L'API Core est injoignable : " + PanneReseau.Decrire(e), e);
        }
    }

    /// <summary>
    /// ProblemDetails (RFC 9457) en XML que l'API Core renvoie sur une erreur métier :
    /// on garde le détail (message destiné à l'employé) et les extensions (« champ » d'un doublon…).
    /// Un corps absent ou illisible donne null : l'erreur reste signalée par son statut.
    /// </summary>
    private static async Task<ProblemeApi?> LireProblemeAsync(HttpResponseMessage reponse, CancellationToken ct)
    {
        try
        {
            var texte = await reponse.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(texte)) return null;
            using var lecteur = XmlReader.Create(new StringReader(texte),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var racine = System.Xml.Linq.XElement.Load(lecteur);
            if (racine.Name.LocalName != "problem") return null;
            string? Valeur(string nom) => racine.Elements().FirstOrDefault(e => e.Name.LocalName == nom)?.Value;
            var connus = new HashSet<string> { "type", "title", "status", "detail", "instance" };
            var extensions = racine.Elements()
                .Where(e => !connus.Contains(e.Name.LocalName))
                .GroupBy(e => e.Name.LocalName)
                .ToDictionary(g => g.Key, g => TexteDe(g.First()));
            return new ProblemeApi(Valeur("title"), Valeur("detail"), extensions);
        }
        catch (Exception e) when (e is XmlException or InvalidOperationException or HttpRequestException or IOException)
        {
            return null;
        }
    }

    /// <summary>Texte d'une extension ; ses sous-éléments (liste de messages de validation) sont séparés par un espace.</summary>
    private static string TexteDe(System.Xml.Linq.XElement e) =>
        e.HasElements ? string.Join(" ", e.Descendants().Where(d => !d.HasElements && d.Value.Length > 0).Select(d => d.Value)) : e.Value;

    private static ByteArrayContent Serialiser<T>(T corps)
    {
        var tampon = new MemoryStream();
        using (var ecrivain = XmlWriter.Create(tampon, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
        {
            var espaces = new XmlSerializerNamespaces();
            espaces.Add(string.Empty, string.Empty);
            new XmlSerializer(typeof(T)).Serialize(ecrivain, corps, espaces);
        }
        var contenu = new ByteArrayContent(tampon.ToArray());
        contenu.Headers.ContentType = new MediaTypeHeaderValue("application/xml") { CharSet = "utf-8" };
        return contenu;
    }
}
