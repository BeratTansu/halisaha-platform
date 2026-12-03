using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Players;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeTeammateQueries : ITeammateQueries
{
    public List<TeammateResult> Teammates { get; } = [];
    public (Guid PlayerId, int Take)? Received { get; private set; }

    public Task<IReadOnlyList<TeammateResult>> ListAsync(Guid playerId, int take, CancellationToken cancellationToken)
    {
        Received = (playerId, take);
        return Task.FromResult<IReadOnlyList<TeammateResult>>([.. Teammates.Take(take)]);
    }
}
