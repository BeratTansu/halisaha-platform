using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeMatchRequestRepository(CallLog log, FakeUnitOfWork unitOfWork) : IMatchRequestRepository
{
    public List<MatchRequest> Stored { get; } = [];
    public List<MatchRequest> Added { get; } = [];

    public Task<IReadOnlyList<MatchRequest>> GetPairHistoryAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken)
    {
        log.Record(Where("requests.history"));
        return Task.FromResult<IReadOnlyList<MatchRequest>>(
            Stored.Where(r => r.MatchId == matchId && r.PlayerId == playerId).ToList());
    }

    public Task<MatchRequest?> GetAsync(Guid requestId, Guid matchId, CancellationToken cancellationToken)
    {
        log.Record(Where("requests.get"));
        return Task.FromResult(Stored.SingleOrDefault(r => r.Id == requestId && r.MatchId == matchId));
    }

    public Task<int> CountPendingInvitationsAsync(Guid matchId, CancellationToken cancellationToken)
    {
        log.Record(Where("requests.count_invitations"));
        return Task.FromResult(Stored.Concat(Added).Count(r =>
            r.MatchId == matchId && r.Type == Halisaha.Domain.Enums.RequestType.Invitation && r.Status == Halisaha.Domain.Enums.RequestStatus.Pending));
    }

    public Task<IReadOnlyList<MatchRequest>> GetPendingOfPlayerAsync(Guid playerId, IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken)
    {
        log.Record(Where("requests.pending_of_player"));
        return Task.FromResult<IReadOnlyList<MatchRequest>>([.. Stored.Where(r =>
            r.PlayerId == playerId && matchIds.Contains(r.MatchId) && r.Status == Halisaha.Domain.Enums.RequestStatus.Pending)]);
    }

    public Task<IReadOnlyList<Guid>> GetPendingPlayerIdsAsync(Guid matchId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(
            [.. Stored.Where(r => r.MatchId == matchId && r.Status == Halisaha.Domain.Enums.RequestStatus.Pending).Select(r => r.PlayerId)]);

    public void Add(MatchRequest request)
    {
        log.Record(Where("requests.add"));
        Added.Add(request);
    }

    private string Where(string call) => unitOfWork.InTransaction ? $"{call} (in transaction)" : $"{call} (OUTSIDE transaction)";
}
