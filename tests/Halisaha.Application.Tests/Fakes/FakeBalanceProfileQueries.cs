using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeBalanceProfileQueries : IBalanceProfileQueries
{
    public Dictionary<Guid, BalanceProfileSnapshot> Profiles { get; } = [];

    public int Calls { get; private set; }

    public Task<IReadOnlyDictionary<Guid, BalanceProfileSnapshot>> GetAsync(IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult<IReadOnlyDictionary<Guid, BalanceProfileSnapshot>>(
            Profiles.Where(p => playerIds.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value));
    }
}
