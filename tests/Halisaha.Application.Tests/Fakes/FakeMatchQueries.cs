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
}
