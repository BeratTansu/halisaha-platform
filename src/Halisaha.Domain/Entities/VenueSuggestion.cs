using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Entities;

/// <summary>
/// "Saham listede yok" (Dilim 36c): oyuncunun önerisi. Kendiliğinden saha olmaz; yönetici sahayı koordinatıyla ekleyince onaylanır ya da
/// nedeniyle kapatılır. Öneren hesabını silince <see cref="SuggestedById"/> boşalır. Karar verilmiş öneri 180 gün sonra silinir.
/// </summary>
public class VenueSuggestion : INotificationSource
{
    public const int MaxNameLength = 100;
    public const int MaxNoteLength = 250;

    /// <summary>Bir oyuncunun aynı anda bekleyen en çok önerisi: liste şakayla dolmasın.</summary>
    public const int MaxPendingPerPlayer = 5;

    public static readonly TimeSpan Retention = TimeSpan.FromDays(180);

    private readonly List<Notification> _notifications = [];

    public Guid Id { get; private set; }
    public Guid? SuggestedById { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int DistrictId { get; private set; }
    public District? District { get; private set; }

    /// <summary>"Nerede?": adres, tarif ya da harita bağlantısı; isteğe bağlı. Yalnızca yönetici ve öneren görür.</summary>
    public string? Note { get; private set; }

    public VenueSuggestionStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>Onaylanınca eklenen saha.</summary>
    public int? VenueId { get; private set; }
    public Venue? Venue { get; private set; }

    private VenueSuggestion() { } // EF Core

    public VenueSuggestion(Guid suggestedById, string name, int districtId, string? note, DateTimeOffset now)
    {
        if (suggestedById == Guid.Empty)
        {
            throw new ArgumentException("The suggesting player is required.", nameof(suggestedById));
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength)
        {
            throw DomainException.Validation("venue_suggestion.invalid_name", $"The name is required and at most {MaxNameLength} characters.");
        }

        var cleaned = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (cleaned?.Length > MaxNoteLength)
        {
            throw DomainException.Validation("venue_suggestion.note_too_long", $"The note can be at most {MaxNoteLength} characters.");
        }

        Id = Guid.NewGuid();
        SuggestedById = suggestedById;
        Name = name.Trim();
        DistrictId = districtId;
        Note = cleaned;
        Status = VenueSuggestionStatus.Pending;
        CreatedAt = now;
    }

    /// <summary>Saha eklendi; öneren haber alır.</summary>
    public void Approve(Venue venue, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(venue);
        Decide(VenueSuggestionStatus.Approved, now);
        Venue = venue;
        if (SuggestedById is { } recipient)
        {
            _notifications.Add(new Notification(recipient, NotificationType.VenueSuggestionApproved, matchId: null, actorUserId: null, now));
        }
    }

    /// <summary>Eklenmedi: zaten listede ya da doğrulanamadı. Bildirim gitmez; öneren kendi listesinde nedenini görür.</summary>
    public void Decline(VenueSuggestionStatus reason, DateTimeOffset now)
    {
        if (reason is not (VenueSuggestionStatus.AlreadyListed or VenueSuggestionStatus.NotVerified))
        {
            throw DomainException.Validation("venue_suggestion.invalid_reason", "The reason must be AlreadyListed or NotVerified.");
        }

        Decide(reason, now);
    }

    public IReadOnlyList<Notification> TakeNotifications()
    {
        var taken = _notifications.ToList();
        _notifications.Clear();
        return taken;
    }

    private void Decide(VenueSuggestionStatus status, DateTimeOffset now)
    {
        if (Status != VenueSuggestionStatus.Pending)
        {
            throw DomainException.Conflict("venue_suggestion.already_decided", "The suggestion has already been decided.");
        }

        (Status, DecidedAt) = (status, now);
    }
}
