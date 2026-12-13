using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Entities;

/// <summary>
/// Bir oyuncunun başka bir oyuncuyu bildirmesi (Dilim 26, A8). Bildiren ayrıca engeller (aynı işlemde). Bildirilen hiçbir yerde
/// öğrenmez; notu yalnızca admin görür. İncelenince <see cref="ReviewedAt"/> dolar; askıya alma Parti 2'de. Saklama: 180 gün
/// (KVKK envanteri; askıya almaya dayanak olanınki Parti 2'de ayrıca). Bildiren hesabını silerse <see cref="ReporterId"/> boşalır.
/// </summary>
public class Report
{
    public Guid Id { get; private set; }

    /// <summary>Bildiren; hesabını silince <c>null</c> (bildirim kalır, kim olduğu gider).</summary>
    public Guid? ReporterId { get; private set; }

    public Guid ReportedId { get; private set; }
    public ReportReason Reason { get; private set; }

    /// <summary>İsteğe bağlı kısa not (en fazla <see cref="ReportPolicy.MaxNoteLength"/>); boşsa <c>null</c>.</summary>
    public string? Note { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public Guid? ReviewedById { get; private set; }

    private Report() { } // EF Core

    internal Report(Guid reporterId, Guid reportedId, ReportReason reason, string? note, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        ReporterId = reporterId;
        ReportedId = reportedId;
        Reason = reason;
        Note = note;
        CreatedAt = now;
    }

    /// <summary>Admin baktı. Tekrar çağrılabilir: ilk inceleme kalır.</summary>
    public void MarkReviewed(Guid adminId, DateTimeOffset now)
    {
        if (ReviewedAt is not null)
        {
            return;
        }

        ReviewedAt = now;
        ReviewedById = adminId;
    }
}
