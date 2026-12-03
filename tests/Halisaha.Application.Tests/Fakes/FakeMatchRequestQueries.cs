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

    public List<MyInvitationRow> MyInvitations { get; } = [];
    public (Guid PlayerId, DateTimeOffset Now)? ReceivedInvitationsQuery { get; private set; }

    public Task<IReadOnlyList<MyInvitationRow>> ListMyInvitationsAsync(Guid playerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ReceivedInvitationsQuery = (playerId, now);
        return Task.FromResult<IReadOnlyList<MyInvitationRow>>(MyInvitations);
    }
}
