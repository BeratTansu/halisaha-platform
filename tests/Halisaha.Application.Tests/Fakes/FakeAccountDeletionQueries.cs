using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeAccountDeletionQueries(CallLog log, FakeUnitOfWork unitOfWork) : IAccountDeletionQueries
{
    public DeletionPreview Preview { get; set; } = new([], [], [], 0);

    public Task<DeletionPreview> GetPreviewAsync(Guid playerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "deletions.preview (in transaction)" : "deletions.preview (outside transaction)");
        return Task.FromResult(Preview);
    }
}
