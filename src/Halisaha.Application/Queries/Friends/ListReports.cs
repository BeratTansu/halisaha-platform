using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Queries.Friends;

/// <summary>
/// Admin listesinde bir bildirim (B7): kim kimi (bildiren hesabını sildiyse ad yok), sebep, not, ne zaman, incelendi mi. Ad tam
/// (admin, "Ad Soyad"); bildirilen Id'siyle (Parti 2'de askıya alma için).
/// </summary>
public sealed record AdminReportResult(
    Guid Id,
    string? ReporterName,
    Guid ReportedId,
    string ReportedName,
    ReportReason Reason,
    string? Note,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReviewedAt)
{
    /// <summary>Dilim 32: bir mesajdan bildirildiyse o mesajın metni.</summary>
    public string? MessageText { get; init; }

    /// <summary>Parti 2 (V1 A): bildirilen hakkındaki açık bildirim sayısı ("3 açık bildirim").</summary>
    public int ReportedOpenReports { get; init; }

    /// <summary>Parti 2: bildirilen şu an askıda mı (kartta "Askıya al" yerine "Askıda").</summary>
    public bool ReportedSuspended { get; init; }
}

public sealed record ListReportsQuery(bool OpenOnly);

public sealed class ListReportsHandler(IReportStore reports)
{
    public const int MaxListed = 200;

    public Task<IReadOnlyList<AdminReportResult>> HandleAsync(ListReportsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return reports.ListAsync(query.OpenOnly, MaxListed, cancellationToken);
    }
}
