using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeMvpVoteRepository(CallLog log, FakeUnitOfWork unitOfWork) : IMvpVoteRepository
{
    public List<MvpVote> Stored { get; } = [];

    /// <summary>Açıklanacak maçlar: sahte, testin verdiği liste; istenen kesim anı kaydedilir.</summary>
    public List<Guid> Due { get; } = [];

    public DateTimeOffset? ReceivedCutoff { get; private set; }

    public Task<IReadOnlyList<MvpVote>> GetForMatchAsync(Guid matchId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "mvp.votes (in transaction)" : "mvp.votes (OUTSIDE transaction)");
        return Task.FromResult<IReadOnlyList<MvpVote>>([.. Stored.Where(v => v.MatchId == matchId)]);
    }

    public void Add(MvpVote vote)
    {
        log.Record(unitOfWork.InTransaction ? "mvp.add (in transaction)" : "mvp.add (OUTSIDE transaction)");
        Stored.Add(vote);
    }

    public Task<IReadOnlyList<Guid>> GetMatchesDueForRevealAsync(DateTimeOffset completedBefore, CancellationToken cancellationToken)
    {
        ReceivedCutoff = completedBefore;
        return Task.FromResult<IReadOnlyList<Guid>>([.. Due]);
    }
}
