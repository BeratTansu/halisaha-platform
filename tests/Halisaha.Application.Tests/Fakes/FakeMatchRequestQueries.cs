using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Requests;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeMatchRequestQueries : IMatchRequestQueries
{
    public Guid? OrganizerId { get; set; }
    public List<PendingApplicationResult> Pending { get; } = [];
    public bool ListWasRead { get; private set; }

    public Task<Guid?> GetOrganizerIdAsync(Guid matchId, CancellationToken cancellationToken) => Task.FromResult(OrganizerId);

    public Task<IReadOnlyList<PendingApplicationResult>> ListPendingApplicationsAsync(Guid matchId, CancellationToken cancellationToken)
    {
        ListWasRead = true;
        return Task.FromResult<IReadOnlyList<PendingApplicationResult>>(Pending);
    }
}
