using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Players;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeTeammateQueries : ITeammateQueries
{
    public List<TeammateResult> Teammates { get; } = [];
    public (Guid PlayerId, int Take)? Received { get; private set; }

    /// <summary>Birlikte oynamış çiftler (sıra önemsiz).</summary>
    public HashSet<(Guid, Guid)> PlayedTogether { get; } = [];

    public Task<bool> PlayedTogetherAsync(Guid playerId, Guid otherId, CancellationToken cancellationToken) =>
        Task.FromResult(PlayedTogether.Contains((playerId, otherId)) || PlayedTogether.Contains((otherId, playerId)));

    public Task<IReadOnlyList<TeammateResult>> ListAsync(Guid playerId, int take, CancellationToken cancellationToken)
    {
        Received = (playerId, take);
        return Task.FromResult<IReadOnlyList<TeammateResult>>([.. Teammates.Take(take)]);
    }
}
