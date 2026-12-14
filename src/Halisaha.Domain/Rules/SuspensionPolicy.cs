using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Askıya alma kuralları (Dilim 26 Parti 2). Sıra: iç not (400) → profilin durumu (409). Askı süresizdir (D1), yalnızca admin kaldırır.
/// Askıya alınırken kişi hakkındaki açık bildirimler incelendi olur ve dayanak olarak kayda yazılır. Yaklaşan maçlara ne olacağı
/// burada değil: hesap silmedeki kural (<see cref="AccountDeletion"/>, D2).
/// </summary>
public static class SuspensionPolicy
{
    public const int MaxNoteLength = 280;

    /// <summary>
    /// Saklama (KVKK envanteri, tahmin; hukukçuya soruldu): kaldırılmış askı kaydı ve dayanak bildirimleri bu süre sonra silinir.
    /// Açık askının kaydı askı sürdükçe kalır.
    /// </summary>
    public static readonly TimeSpan RetentionAfterLift = TimeSpan.FromDays(365);

    public static Suspension Suspend(
        PlayerProfile profile, Guid adminId, string? note, IReadOnlyCollection<Report> openReports, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(openReports);

        var cleaned = ReportPolicy.CleanNote(note)
            ?? throw DomainException.Validation("suspension.note_required", "Write an internal note: why is this account suspended?");
        if (cleaned.Length > MaxNoteLength)
        {
            throw DomainException.Validation("suspension.note_too_long", $"The note can have at most {MaxNoteLength} characters.");
        }

        if (profile.IsDeleted)
        {
            throw DomainException.Conflict("profile.deleted", "The account has been deleted.");
        }

        if (profile.IsSuspended)
        {
            throw AlreadyActive();
        }

        foreach (var report in openReports)
        {
            if (report.ReportedId != profile.UserId)
            {
                throw new ArgumentException($"Report {report.Id} is about another player.", nameof(openReports));
            }

            report.MarkReviewed(adminId, now);
        }

        profile.MarkSuspended(now);
        return new Suspension(profile.UserId, adminId, cleaned, [.. openReports.Select(r => r.Id).Order()], now);
    }

    /// <summary>
    /// Askıyı kaldırır (D7): profil, arkadaşlıklar, geçmiş ve bekleyen istekler kendiliğinden geri gelir (hiçbiri silinmemişti). İptal
    /// edilen maçlar geri gelmez (D2). Askıda değilse 409 <c>suspension.not_active</c>.
    /// </summary>
    public static void Lift(PlayerProfile profile, Suspension? active, Guid adminId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.IsSuspended || active is not { IsActive: true })
        {
            throw NotActive();
        }

        if (active.UserId != profile.UserId)
        {
            throw new ArgumentException("The suspension belongs to another player.", nameof(active));
        }

        profile.ClearSuspension();
        active.MarkLifted(adminId, now);
    }

    public static DomainException AlreadyActive() =>
        DomainException.Conflict("suspension.already_active", "This account is already suspended.");

    public static DomainException NotActive() =>
        DomainException.Conflict("suspension.not_active", "This account is not suspended.");
}
