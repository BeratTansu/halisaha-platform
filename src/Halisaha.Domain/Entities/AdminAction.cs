using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Entities;

/// <summary>
/// İşlem kaydı (Dilim 36b): hangi yönetici ne yaptı. İşle aynı transaction'da yazılır, değiştirilmez. Yalnızca Id tutar; adlar okunurken
/// kullanıcı ve saha tablosundan gelir, silinen hesap burada da kendiliğinden anonimleşir. Saklama bir yıl.
/// </summary>
public class AdminAction
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(365);

    public Guid Id { get; private set; }
    public Guid AdminId { get; private set; }
    public AdminActionType Type { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public int? VenueId { get; private set; }
    public Venue? Venue { get; private set; }

    /// <summary>İşlemin konusu olan üye (askı, şikâyet).</summary>
    public Guid? UserId { get; private set; }

    /// <summary>
    /// Saha güncellemesinde değişen alanlar ("name,phone"); reddedilen öneride önerilen sahanın adı. Kişi bilgisi, iç not ve şikâyet
    /// metni yazılmaz.
    /// </summary>
    public string? Detail { get; private set; }

    private AdminAction() { } // EF Core

    private AdminAction(Guid adminId, AdminActionType type, DateTimeOffset now)
    {
        if (adminId == Guid.Empty)
        {
            throw new ArgumentException("Admin is required.", nameof(adminId));
        }

        Id = Guid.NewGuid();
        AdminId = adminId;
        Type = type;
        CreatedAt = now;
    }

    /// <param name="venue">Yeni saha da olur: Id'si aynı kayıtta oluşur, o yüzden nesnenin kendisi.</param>
    public static AdminAction OnVenue(Guid adminId, AdminActionType type, Venue venue, DateTimeOffset now, string? detail = null)
    {
        ArgumentNullException.ThrowIfNull(venue);
        return new AdminAction(adminId, type, now) { Venue = venue, VenueId = venue.Id == 0 ? null : venue.Id, Detail = detail };
    }

    public static AdminAction OnMember(Guid adminId, AdminActionType type, Guid userId, DateTimeOffset now) =>
        new(adminId, type, now) { UserId = userId };

    /// <summary>Bildirilen takım (Karar 42); <paramref name="squadName"/> bildirildiği andaki ad.</summary>
    public static AdminAction OnSquad(Guid adminId, AdminActionType type, string squadName, DateTimeOffset now) =>
        new(adminId, type, now) { Detail = squadName };

    public static AdminAction OnSuggestion(Guid adminId, string suggestedName, DateTimeOffset now) =>
        new(adminId, AdminActionType.SuggestionDeclined, now) { Detail = suggestedName };
}
