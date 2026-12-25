using Halisaha.Domain.Common;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Entities;

/// <summary>
/// Uygunsuz takım adının bildirilmesi (Karar 42-8). Kişi bildiriminden (<see cref="Report"/>) ayrı: konusu ad, engel ve askı doğurmaz.
/// Bildirimi yalnızca site yöneticisi görür; saklama kişi bildirimiyle aynı.
/// </summary>
public class SquadReport
{
    public Guid Id { get; private set; }
    public Guid SquadId { get; private set; }

    /// <summary>Bildiren; hesabını silince boşalır.</summary>
    public Guid? ReporterId { get; private set; }

    /// <summary>Bildirildiği andaki ad: kaptan sonradan değiştirse de yönetici neyin bildirildiğini görür.</summary>
    public string SquadName { get; private set; } = string.Empty;

    public string? Note { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }

    private SquadReport() { } // EF Core

    /// <param name="hasOpen">Bu kişinin bu takım için incelenmemiş bildirimi var.</param>
    /// <param name="sentLastDay">Kişinin son bir günde yaptığı takım bildirimi.</param>
    public static SquadReport Create(Squad squad, Guid reporterId, string? note, bool hasOpen, int sentLastDay, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(squad);
        var cleaned = ReportPolicy.CleanNote(note);
        if (cleaned is { Length: > ReportPolicy.MaxNoteLength })
        {
            throw DomainException.Validation("report.note_too_long", $"The note can have at most {ReportPolicy.MaxNoteLength} characters.");
        }

        if (squad.IsClosed)
        {
            throw Errors.SquadErrors.NotFound();
        }

        if (hasOpen)
        {
            throw AlreadyOpen();
        }

        if (sentLastDay >= ReportPolicy.MaxReportsPerDay)
        {
            throw DomainException.TooManyRequests("squad_report.too_many", "Too many reports in a day. Try again tomorrow.");
        }

        return new SquadReport
        {
            Id = Guid.NewGuid(), SquadId = squad.Id, ReporterId = reporterId, SquadName = squad.Name, Note = cleaned, CreatedAt = now,
        };
    }

    public void MarkReviewed(DateTimeOffset now) => ReviewedAt ??= now;

    public static DomainException AlreadyOpen() =>
        DomainException.Conflict("squad_report.already_open", "You have already reported this team; it is waiting for review.");
}
