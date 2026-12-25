using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Avatars;

/// <summary>Image de chaque employé. Tout employé connecté voit celles de ses collègues, et ne change que la sienne.</summary>
public class AvatarService(IStarBankDbContext db, TimeProvider horloge)
{
    /// <summary>600 Ko : une fois en base64 dans le XML, la requête reste sous la limite de 1 Mo du nginx de l'API.</summary>
    public const int OctetsMax = 600 * 1024;

    /// <summary>Employés qui ont fait un choix ; les autres gardent le dessin par défaut du back-office.</summary>
    public async Task<AvatarListeDto> ListerAsync(CancellationToken ct) => new()
    {
        Elements = await db.Avatars.AsNoTracking()
            .Select(a => new AvatarDto { EmployeId = a.EmployeId, Dessin = a.Dessin, Version = a.Version })
            .ToListAsync(ct)
    };

    public async Task<PhotoDto> PhotoAsync(Guid employeId, CancellationToken ct) =>
        await db.Avatars.AsNoTracking()
            .Where(a => a.EmployeId == employeId && a.Photo != null)
            .Select(a => new PhotoDto { Type = a.TypePhoto!, Contenu = a.Photo! })
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Photo", employeId);

    public Task<AvatarDto> ChoisirDessinAsync(Guid employeId, string dessin, CancellationToken ct) =>
        EnregistrerAsync(employeId, dessin, null, null, ct);

    public Task<AvatarDto> EnregistrerPhotoAsync(Guid employeId, byte[] contenu, CancellationToken ct)
    {
        if (contenu.Length > OctetsMax)
            throw new DomainException("La photo dépasse 600 Ko. Choisissez une image plus légère.");
        var type = TypeImage(contenu)
            ?? throw new DomainException("Ce fichier n'est pas une photo JPEG, PNG ou WebP.");
        return EnregistrerAsync(employeId, null, contenu, type, ct);
    }

    private async Task<AvatarDto> EnregistrerAsync(Guid employeId, string? dessin, byte[]? photo, string? type, CancellationToken ct)
    {
        var avatar = await db.Avatars.FirstOrDefaultAsync(a => a.EmployeId == employeId, ct);
        if (avatar is null) db.Avatars.Add(avatar = new AvatarEmploye { EmployeId = employeId });
        (avatar.Dessin, avatar.Photo, avatar.TypePhoto) = (dessin, photo, type);
        avatar.Version = Guid.NewGuid();
        avatar.ModifieLe = horloge.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return new AvatarDto { EmployeId = employeId, Dessin = dessin, Version = avatar.Version };
    }

    /// <summary>
    /// Type reconnu aux premiers octets, ou null. Le SVG est refusé avec le reste : il peut contenir du script.
    /// </summary>
    public static string? TypeImage(ReadOnlySpan<byte> o) =>
        o.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : o.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "image/png"
        : o.Length > 12 && o.StartsWith("RIFF"u8) && o[8..].StartsWith("WEBP"u8) ? "image/webp"
        : null;
}
