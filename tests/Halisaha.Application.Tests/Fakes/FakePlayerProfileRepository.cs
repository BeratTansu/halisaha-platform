using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakePlayerProfileRepository(CallLog log, FakeUnitOfWork unitOfWork) : IPlayerProfileRepository
{
    public List<PlayerProfile> Added { get; } = [];

    /// <summary>GetAsync'in döndüreceği profiller (Dilim 17).</summary>
    public Dictionary<Guid, PlayerProfile> Stored { get; } = [];

    public Task<PlayerProfile?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "profiles.get (in transaction)" : "profiles.get (OUTSIDE transaction)");
        return Task.FromResult(Stored.GetValueOrDefault(userId));
    }

    /// <summary>Parti 2: durum <see cref="Stored"/>'daki profilden okunur.</summary>
    public Task<ProfileLockState> LockAsync(Guid userId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "profiles.lock (in transaction)" : "profiles.lock (OUTSIDE transaction)");
        return Task.FromResult(Stored.GetValueOrDefault(userId) switch
        {
            null => ProfileLockState.Missing,
            { IsDeleted: true } => ProfileLockState.Deleted,
            { IsSuspended: true } => ProfileLockState.Suspended,
            _ => ProfileLockState.Active,
        });
    }

    public void Add(PlayerProfile profile)
    {
        log.Record(unitOfWork.InTransaction ? "profiles.add (in transaction)" : "profiles.add (OUTSIDE transaction)");
        Added.Add(profile);
    }
}
