using Halisaha.Application.Queries.Admin;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>İşlem kaydı (Dilim 36b). <see cref="Add"/> işin transaction'ı içinde çağrılır: iş geri alınırsa kaydı da kalmaz.</summary>
public interface IAdminActionLog
{
    void Add(AdminAction action);

    Task<(IReadOnlyList<AdminActionResult> Items, int Total)> ListAsync(
        AdminActionGroup? group, int skip, int take, CancellationToken cancellationToken);

    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
