using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Dilim 27: havuz okumaları; varsayılan boş il.</summary>
public sealed class FakePoolQueries : IPoolQueries
{
    public PoolFacts Facts { get; set; } = new(
        [], [], new Dictionary<Guid, IReadOnlyList<DateTimeOffset>>(), new HashSet<(Guid, Guid)>(), new HashSet<(Guid, Guid)>(),
        new HashSet<(Guid, Guid)>(), new HashSet<(Guid, Guid)>(), new HashSet<(Guid, Guid)>());

    public Dictionary<Guid, IReadOnlyList<DateTimeOffset>> Busy { get; } = [];

    public Task<PoolFacts> GetAsync(int provinceId, DateTimeOffset now, int maxMatches, Guid? onlyPlayerId, CancellationToken cancellationToken) =>
        Task.FromResult(Facts);

    public Task<IReadOnlyDictionary<Guid, IReadOnlyList<DateTimeOffset>>> ListBusyAsync(
        IReadOnlyCollection<Guid> playerIds, DateTimeOffset startingFrom, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<DateTimeOffset>>>(
            Busy.Where(kv => playerIds.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value));
}
