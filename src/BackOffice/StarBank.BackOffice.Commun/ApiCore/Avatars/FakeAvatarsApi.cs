using System.Collections.Concurrent;
using System.Net;

namespace StarBank.BackOffice.Commun.ApiCore.Avatars;

/// <summary>Démonstration : quelques employés ont déjà choisi un dessin, les autres ont l'image de leur statut. Les choix et les photos restent en mémoire tant que l'application tourne. Mêmes formats admis que l'API Core.</summary>
public sealed class FakeAvatarsApi : IAvatarsApi
{
    private readonly ConcurrentDictionary<Guid, (ChoixAvatar Choix, PhotoEmploye? Photo)> _avatars = new(
        new[] { (101, "tortue"), (1002, "chouette"), (1005, "perroquet"), (1010, "baobab"), (1013, "calao") }.Select(d =>
        {
            var id = Guid.Parse($"6f1c2a4e-0000-4000-8000-{d.Item1:D12}");
            return KeyValuePair.Create(id, (new ChoixAvatar(id, d.Item2, id), (PhotoEmploye?)null));
        }));

    public Task<IReadOnlyList<ChoixAvatar>> ListerAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ChoixAvatar>>(_avatars.Values.Select(a => a.Choix).ToList());

    public Task<PhotoEmploye?> LirePhotoAsync(Guid employeId, CancellationToken ct) =>
        Task.FromResult(_avatars.TryGetValue(employeId, out var a) ? a.Photo : null);

    public Task ChoisirDessinAsync(Guid moi, string dessin, CancellationToken ct)
    {
        _avatars[moi] = (new ChoixAvatar(moi, dessin, Guid.NewGuid()), null);
        return Task.CompletedTask;
    }

    public Task EnvoyerPhotoAsync(Guid moi, byte[] contenu, CancellationToken ct)
    {
        var type = Type(contenu) ?? throw new ApiCoreException(HttpStatusCode.UnprocessableEntity, "L'API Core a répondu 422.",
            probleme: new ProblemeApi("Règle métier non respectée", "Ce fichier n'est pas une photo JPEG, PNG ou WebP.", new Dictionary<string, string>()));
        _avatars[moi] = (new ChoixAvatar(moi, null, Guid.NewGuid()), new PhotoEmploye(type, contenu));
        return Task.CompletedTask;
    }

    private static string? Type(ReadOnlySpan<byte> o) =>
        o.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : o.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) ? "image/png"
        : o.Length > 12 && o.StartsWith("RIFF"u8) && o[8..].StartsWith("WEBP"u8) ? "image/webp"
        : null;
}
