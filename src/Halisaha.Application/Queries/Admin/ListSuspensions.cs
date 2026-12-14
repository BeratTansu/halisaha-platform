using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Queries.Admin;

/// <summary>
/// "Askıdakiler"de bir kişi (admin): tam ad, ne zaman ve kim askıya aldı (admin hesabı yoksa ad yok), iç not, dayanak bildirim sayısı.
/// </summary>
public sealed record ActiveSuspensionResult(
    Guid UserId, string FullName, DateTimeOffset SuspendedAt, string? SuspendedByName, string Note, int ReportCount);

public sealed record ListSuspensionsQuery;

/// <summary><c>GET /api/admin/suspensions</c>: açık askılar, en yeni üstte, en çok 200.</summary>
public sealed class ListSuspensionsHandler(ISuspensionStore suspensions)
{
    public const int MaxListed = 200;

    public Task<IReadOnlyList<ActiveSuspensionResult>> HandleAsync(ListSuspensionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return suspensions.ListActiveAsync(MaxListed, cancellationToken);
    }
}
