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
    DateTimeOffset? ReviewedAt);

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
