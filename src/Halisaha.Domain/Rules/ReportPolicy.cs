using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Bildirme kuralları (Dilim 26, A8 + B6). Sıra: kendin (400) → sebep ve not (400) → tanıyor musun (403: arkadaşın, sana istek
/// atan ya da son 30 günde aynı maçta olduğun) → açık bildirimin var mı (409) → günlük sınır (429).
/// </summary>
public static class ReportPolicy
{
    public const int MaxNoteLength = 280;
    public const int MaxReportsPerDay = 10;

    /// <summary>Aynı maçta olmanın sayıldığı pencere (B6).</summary>
    public static readonly TimeSpan SharedMatchWindow = TimeSpan.FromDays(30);

    /// <summary>Saklama: bu süreden eski bildirim silinir (Parti 1'de askıya alma yok, hepsi için aynı).</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(180);

    public static Report Create(
        Guid reporterId, Guid reportedId, ReportReason reason, string? note, bool acquainted, bool hasOpenReport, int reportsLastDay,
        DateTimeOffset now, string? messageText = null)
    {
        if (reporterId == reportedId)
        {
            throw DomainException.Validation("report.self", "You cannot report yourself.");
        }

        if (!Enum.IsDefined(reason))
        {
            throw DomainException.Validation("report.invalid_reason", "Choose a reason.");
        }

        var cleaned = CleanNote(note);
        if (cleaned is { Length: > MaxNoteLength })
        {
            throw DomainException.Validation("report.note_too_long", $"The note can have at most {MaxNoteLength} characters.");
        }

        if (!acquainted)
        {
            throw DomainException.Forbidden(
                "report.not_allowed", "You can report a friend, someone who sent you a friend request, or someone from a recent match.");
        }

        if (hasOpenReport)
        {
            throw DomainException.Conflict("report.already_open", "You have already reported this player; it is waiting for review.");
        }

        if (reportsLastDay >= MaxReportsPerDay)
        {
            throw DomainException.TooManyRequests("report.too_many", "Too many reports today. Try again tomorrow.");
        }

        return new Report(reporterId, reportedId, reason, cleaned, messageText, now);
    }

    /// <summary>Not: kontrol karakterleri boşluğa, baştaki/sondaki boşluk atılır; boşsa <c>null</c>.</summary>
    public static string? CleanNote(string? note)
    {
        if (note is null)
        {
            return null;
        }

        var text = new string([.. note.Select(c => char.IsControl(c) ? ' ' : c)]).Trim();
        return text.Length == 0 ? null : text;
    }
}
