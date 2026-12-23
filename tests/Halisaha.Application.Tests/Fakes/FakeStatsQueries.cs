using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Stats;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Testin verdiği satırları döner (Dilim 30).</summary>
internal sealed class FakeStatsQueries : IStatsQueries
{
    public MatchStatsSnapshot? Match { get; set; }

    public PlayerTotals Totals { get; set; } = new(0, 0, 0, 0, 0, 0, 0);

    public List<PlayedMatchRow> Played { get; } = [];

    public List<RankedPlayerRow> Ranked { get; } = [];

    public Task<MatchStatsSnapshot?> GetMatchAsync(Guid matchId, CancellationToken cancellationToken) => Task.FromResult(Match);

    public Task<IReadOnlyDictionary<Guid, PlayerTotals>> GetTotalsAsync(IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, PlayerTotals>>(playerIds.ToDictionary(id => id, _ => Totals));

    public Task<IReadOnlyList<PlayedMatchRow>> ListPlayedAsync(Guid playerId, int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PlayedMatchRow>>([.. Played.Skip(skip).Take(take)]);

    public Task<IReadOnlyList<RankedPlayerRow>> ListRankedAsync(Guid viewerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RankedPlayerRow>>(Ranked);
}
