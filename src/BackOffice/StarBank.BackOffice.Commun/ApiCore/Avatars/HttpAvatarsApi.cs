using System.Xml.Serialization;

namespace StarBank.BackOffice.Commun.ApiCore.Avatars;

public sealed class HttpAvatarsApi(HttpClient http) : XmlApiClient(http), IAvatarsApi
{
    public async Task<IReadOnlyList<ChoixAvatar>> ListerAsync(CancellationToken ct) =>
        (await GetAsync<AvatarsXml>("api/avatars", ct)).Elements.Select(a => new ChoixAvatar(a.EmployeId, a.Dessin, a.Version)).ToList();

    public async Task<PhotoEmploye?> LirePhotoAsync(Guid employeId, CancellationToken ct) =>
        await GetOuNullSi404Async<PhotoXml>($"api/avatars/{employeId}/photo", ct) is { } p ? new PhotoEmploye(p.Type, p.Contenu) : null;

    public Task ChoisirDessinAsync(Guid moi, string dessin, CancellationToken ct) =>
        PutAsync<ChoixDessinXml, AvatarXml>("api/avatars/moi/dessin", new ChoixDessinXml { Dessin = dessin }, ct);

    public Task EnvoyerPhotoAsync(Guid moi, byte[] contenu, CancellationToken ct) =>
        PutAsync<NouvellePhotoXml, AvatarXml>("api/avatars/moi/photo", new NouvellePhotoXml { Contenu = contenu }, ct);
}

[XmlRoot("Avatars")]
public sealed class AvatarsXml
{
    [XmlElement("Avatar")] public List<AvatarXml> Elements { get; set; } = [];
}

[XmlRoot("Avatar"), XmlType("Avatar")]
public sealed class AvatarXml
{
    public Guid EmployeId { get; set; }
    public string? Dessin { get; set; }
    public Guid Version { get; set; }
}

[XmlRoot("Photo")]
public sealed class PhotoXml
{
    public string Type { get; set; } = string.Empty;
    public byte[] Contenu { get; set; } = [];
}

[XmlRoot("ChoixDessin")]
public sealed class ChoixDessinXml
{
    public string Dessin { get; set; } = string.Empty;
}

[XmlRoot("NouvellePhoto")]
public sealed class NouvellePhotoXml
{
    public byte[] Contenu { get; set; } = [];
}
