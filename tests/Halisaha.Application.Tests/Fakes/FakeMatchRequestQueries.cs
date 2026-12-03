using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Requests;
using Halisaha.Domain.Enums;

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

    /// <summary>Türüne göre bekleyen isteklerim: davetler ve başvurular ayrı listeler.</summary>
    public List<MyRequestRow> MyInvitations { get; } = [];
    public List<MyRequestRow> MyApplications { get; } = [];
    public (Guid PlayerId, RequestType Type, DateTimeOffset Now)? ReceivedMyPendingQuery { get; private set; }

    public Task<IReadOnlyList<MyRequestRow>> ListMyPendingAsync(Guid playerId, RequestType type, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ReceivedMyPendingQuery = (playerId, type, now);
        return Task.FromResult<IReadOnlyList<MyRequestRow>>(type == RequestType.Invitation ? MyInvitations : MyApplications);
    }
}
