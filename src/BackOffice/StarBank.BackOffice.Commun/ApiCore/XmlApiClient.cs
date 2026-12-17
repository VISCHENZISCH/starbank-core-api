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

    protected HttpClient Http { get; } = http;

    protected Task<T> GetAsync<T>(string chemin, CancellationToken ct) =>
        EnvoyerAsync<T>(new HttpRequestMessage(HttpMethod.Get, chemin), ct);

    protected Task<TReponse> PostAsync<TCorps, TReponse>(string chemin, TCorps? corps, CancellationToken ct)
    {
        var requete = new HttpRequestMessage(HttpMethod.Post, chemin);
        if (corps is not null) requete.Content = Serialiser(corps);
        return EnvoyerAsync<TReponse>(requete, ct);
    }

    /// <summary>Renvoie null sur 401 (identifiants refusés) au lieu de lever.</summary>
    protected async Task<TReponse?> PostOuNullSi401Async<TCorps, TReponse>(string chemin, TCorps corps, CancellationToken ct)
        where TReponse : class
    {
        try { return await PostAsync<TCorps, TReponse>(chemin, corps, ct); }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.Unauthorized) { return null; }
    }

    private async Task<T> EnvoyerAsync<T>(HttpRequestMessage requete, CancellationToken ct)
    {
        requete.Headers.Accept.Add(Xml);
        HttpResponseMessage reponse;
        try
        {
            reponse = await Http.SendAsync(requete, ct);
        }
        catch (HttpRequestException e)
        {
            throw new ApiCoreException(null, "L'API Core est injoignable.", e);
        }
        catch (TaskCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new ApiCoreException(null, "L'API Core n'a pas répondu à temps.", e);
        }

        using (reponse)
        {
            if (!reponse.IsSuccessStatusCode)
                throw new ApiCoreException(reponse.StatusCode, $"L'API Core a répondu {(int)reponse.StatusCode}.");

            await using var flux = await reponse.Content.ReadAsStreamAsync(ct);
            using var lecteur = XmlReader.Create(flux, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, Async = true });
            return (T)new XmlSerializer(typeof(T)).Deserialize(lecteur)!;
        }
    }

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
