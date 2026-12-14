using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Dilim 27: bellekte müsaitlik satırları.</summary>
public sealed class FakeAvailabilityRepository : IAvailabilityRepository
{
    public Dictionary<Guid, PlayerAvailability> Rows { get; } = [];

    public Task<PlayerAvailability?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Rows.GetValueOrDefault(userId));

    public void Add(PlayerAvailability availability) => Rows.Add(availability.UserId, availability);

    public Task<int> DeleteAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Rows.Remove(userId) ? 1 : 0);

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var expired = Rows.Values.Where(a => a.ExpiresAt <= now).Select(a => a.UserId).ToList();
        expired.ForEach(id => Rows.Remove(id));
        return Task.FromResult(expired.Count);
    }
}
