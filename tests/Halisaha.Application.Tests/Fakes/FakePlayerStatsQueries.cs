using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakePlayerStatsQueries : IPlayerStatsQueries
{
    public Dictionary<Guid, PlayerStatsSnapshot> Snapshots { get; } = [];

    /// <summary>Kaç kez çağrıldığı: admin için hiç çağrılmamalı.</summary>
    public int Calls { get; private set; }

    public IReadOnlyCollection<Guid>? ReceivedIds { get; private set; }

    public Task<IReadOnlyDictionary<Guid, PlayerStatsSnapshot>> GetAsync(IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken)
    {
        Calls++;
        ReceivedIds = playerIds;
        return Task.FromResult<IReadOnlyDictionary<Guid, PlayerStatsSnapshot>>(
            Snapshots.Where(s => playerIds.Contains(s.Key)).ToDictionary(s => s.Key, s => s.Value));
    }
}
