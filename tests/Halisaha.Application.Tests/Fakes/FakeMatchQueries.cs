using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Matches;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeMatchQueries : IMatchQueries
{
    public MatchSnapshot? Single { get; set; }
    public Guid? ReceivedMatchId { get; private set; }

    public Task<MatchSnapshot?> GetAsync(Guid matchId, CancellationToken cancellationToken)
    {
        ReceivedMatchId = matchId;
        return Task.FromResult(Single);
    }

    public List<MatchSearchRow> SearchRows { get; } = [];
    public MatchSearchCriteria? ReceivedCriteria { get; private set; }

    public Task<IReadOnlyList<MatchSearchRow>> SearchAsync(MatchSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ReceivedCriteria = criteria;
        return Task.FromResult<IReadOnlyList<MatchSearchRow>>(SearchRows.Take(criteria.Take).ToList());
    }
}
