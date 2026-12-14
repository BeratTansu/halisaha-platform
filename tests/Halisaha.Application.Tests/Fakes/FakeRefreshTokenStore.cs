using Halisaha.Application.Abstractions.Identity;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>
/// Oturum deposunun sahtesi (Dilim 11). Her çağrıyı transaction içinde mi dışında mı olduğuyla kaydeder; yenilemenin
/// sonucu testten ayarlanır. Gerçek kilit ve kurallar Infrastructure testlerinde.
/// </summary>
public sealed class FakeRefreshTokenStore(CallLog log, FakeUnitOfWork unitOfWork) : IRefreshTokenStore
{
    /// <summary>Parti 2: geri alınan bir transaction'ı denemek için.</summary>
    public bool FailEndAll { get; set; }

    public static readonly DateTimeOffset SessionEnd = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    public Guid? StartedFor { get; private set; }

    public string? Rotated { get; private set; }

    public string? Ended { get; private set; }

    public RefreshTokenRotation Rotation { get; set; } =
        RefreshTokenRotation.Rejected(RefreshTokenRotationStatus.Unknown);

    public Task<IssuedRefreshToken> StartSessionAsync(Guid userId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "sessions.start (in transaction)" : "sessions.start (OUTSIDE transaction)");
        StartedFor = userId;
        return Task.FromResult(new IssuedRefreshToken($"refresh-for-{userId}", SessionEnd));
    }

    public Task<RefreshTokenRotation> RotateAsync(string token, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "sessions.rotate (in transaction)" : "sessions.rotate (OUTSIDE transaction)");
        Rotated = token;
        return Task.FromResult(Rotation);
    }

    /// <summary>Dilim 17: (kullanıcı, saklanan token) çiftleri.</summary>
    public List<(Guid UserId, string? Kept)> EndedOthers { get; } = [];

    public Task EndOtherSessionsAsync(Guid userId, string? keepToken, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "sessions.end_others (in transaction)" : "sessions.end_others (OUTSIDE transaction)");
        EndedOthers.Add((userId, keepToken));
        return Task.CompletedTask;
    }

    public Guid? EndedAllFor { get; private set; }

    public Task EndAllSessionsAsync(Guid userId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "sessions.end_all (in transaction)" : "sessions.end_all (OUTSIDE transaction)");
        if (FailEndAll)
        {
            throw new InvalidOperationException("End all sessions failed (test).");
        }

        EndedAllFor = userId;
        return Task.CompletedTask;
    }

    public Task EndSessionAsync(string token, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "sessions.end (in transaction)" : "sessions.end (OUTSIDE transaction)");
        Ended = token;
        return Task.CompletedTask;
    }
}
