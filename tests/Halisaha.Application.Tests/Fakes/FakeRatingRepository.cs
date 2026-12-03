using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeRatingRepository(CallLog log, FakeUnitOfWork unitOfWork) : IRatingRepository
{
    public List<Rating> Stored { get; } = [];

    public Task<IReadOnlyList<Rating>> GetRaterHistoryAsync(Guid matchId, Guid raterId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "ratings.history (in transaction)" : "ratings.history (OUTSIDE transaction)");
        return Task.FromResult<IReadOnlyList<Rating>>([.. Stored.Where(r => r.MatchId == matchId && r.RaterId == raterId)]);
    }

    public void Add(Rating rating)
    {
        log.Record(unitOfWork.InTransaction ? "ratings.add (in transaction)" : "ratings.add (OUTSIDE transaction)");
        Stored.Add(rating);
    }
}
