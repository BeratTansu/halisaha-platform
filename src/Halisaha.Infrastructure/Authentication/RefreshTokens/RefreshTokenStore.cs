using Halisaha.Application.Abstractions.Identity;
using Halisaha.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Authentication.RefreshTokens;

/// <summary>
/// <see cref="IRefreshTokenStore"/>'un EF Core uygulaması (Dilim 11). Kurallar <see cref="RefreshTokenFamily"/>'de;
/// burada kilit, okuma sırası ve unit of work'e ekleme var. SaveChanges ve commit UnitOfWork'ün işidir.
/// </summary>
internal sealed class RefreshTokenStore(
    HalisahaDbContext context,
    IOptions<RefreshTokenOptions> options,
    TimeProvider timeProvider) : IRefreshTokenStore
{
    public async Task<IssuedRefreshToken> StartSessionAsync(Guid userId, CancellationToken cancellationToken)
    {
        EnsureTransaction(nameof(StartSessionAsync));
        var now = timeProvider.GetUtcNow();

        // Kullanıcının artık işe yaramayan aileleri (süresi dolmuş ya da iptal edilmiş): tokenları FK cascade ile gider.
        // Hemen çalışır (SaveChanges beklemez) ama bu transaction'ın içindedir; giriş geri alınırsa silme de geri alınır.
        // Kimse giriş yapmazsa satırlar kalır: toplu temizlik v2.
        await context.Set<RefreshTokenFamily>()
            .Where(f => f.UserId == userId && (f.ExpiresAt <= now || f.RevokedAt != null))
            .ExecuteDeleteAsync(cancellationToken);

        var family = RefreshTokenFamily.Start(userId, now, TimeSpan.FromDays(options.Value.SessionLifetimeDays));
        var (token, value) = RefreshToken.Issue(family.Id, now);
        context.Add(family);
        context.Add(token);

        return new IssuedRefreshToken(value, family.ExpiresAt);
    }

    public async Task<RefreshTokenRotation> RotateAsync(string token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        EnsureFirstReadInTransaction(nameof(RotateAsync));

        var hash = RefreshTokenSecret.Hash(token);
        var locked = await LockFamilyAsync(hash, cancellationToken);
        if (locked is not { } familyId)
        {
            return RefreshTokenRotation.Rejected(RefreshTokenRotationStatus.Unknown);
        }

        // Kilitten SONRA, ayrı cümlelerle yüklenir: READ COMMITTED'da bekleyen yenileme, öncekinin tükettiği token'ı
        // burada görür (MatchRepository.GetForUpdateAsync ile aynı gerekçe). Token kilitten önce yüklenseydi ikinci
        // yenileme onu "tüketilmemiş" sanır ve aile iki dala ayrılırdı.
        var family = await context.Set<RefreshTokenFamily>().SingleAsync(f => f.Id == familyId, cancellationToken);
        var presented = await context.Set<RefreshToken>().SingleAsync(t => t.TokenHash == hash, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var status = family.Rotate(presented, now, out var next);
        if (status != RefreshTokenRotationStatus.Rotated)
        {
            return RefreshTokenRotation.Rejected(status);
        }

        var (nextToken, nextValue) = next!.Value;
        context.Add(nextToken);
        return RefreshTokenRotation.Rotated(family.UserId, new IssuedRefreshToken(nextValue, family.ExpiresAt));
    }

    public async Task EndSessionAsync(string token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        EnsureFirstReadInTransaction(nameof(EndSessionAsync));

        // Yenilemeyle aynı kilit: çıkış ile aynı anda gelen bir yenileme, iptalden sonra çalışır ve Revoked alır.
        if (await LockFamilyAsync(RefreshTokenSecret.Hash(token), cancellationToken) is not { } familyId)
        {
            return;
        }

        var family = await context.Set<RefreshTokenFamily>().SingleAsync(f => f.Id == familyId, cancellationToken);
        family.Revoke(timeProvider.GetUtcNow(), RefreshTokenRevocation.Logout);
    }

    public async Task EndOtherSessionsAsync(Guid userId, string? keepToken, CancellationToken cancellationToken)
    {
        EnsureTransaction(nameof(EndOtherSessionsAsync));

        // Saklanacak aile: token bu kullanıcınınsa. Başkasının çerezi (olmaması gerekir) hiçbir aileyi korumaz.
        Guid? keep = null;
        if (!string.IsNullOrEmpty(keepToken))
        {
            var hash = RefreshTokenSecret.Hash(keepToken);
            keep = await context.Set<RefreshToken>()
                .Where(t => t.TokenHash == hash)
                .Join(context.Set<RefreshTokenFamily>(), t => t.FamilyId, f => f.Id, (t, f) => f)
                .Where(f => f.UserId == userId)
                .Select(f => (Guid?)f.Id)
                .SingleOrDefaultAsync(cancellationToken);
        }

        var now = timeProvider.GetUtcNow();
        await context.Set<RefreshTokenFamily>()
            .Where(f => f.UserId == userId && f.RevokedAt == null && f.Id != keep)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(f => f.RevokedAt, now)
                    .SetProperty(f => f.RevocationReason, RefreshTokenRevocation.PasswordChanged),
                cancellationToken);
    }

    public async Task EndAllSessionsAsync(Guid userId, CancellationToken cancellationToken)
    {
        EnsureTransaction(nameof(EndAllSessionsAsync));
        var now = timeProvider.GetUtcNow();
        await context.Set<RefreshTokenFamily>()
            .Where(f => f.UserId == userId && f.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(f => f.RevokedAt, now)
                    .SetProperty(f => f.RevocationReason, RefreshTokenRevocation.AccountDeleted),
                cancellationToken);
    }

    // Token'ın ailesini bulur ve aile satırını kilitler (FOR NO KEY UPDATE; maç kilidiyle aynı tür: yeni token'ın FK
    // kontrolünün aldığı KEY SHARE ile çakışmaz). Token yoksa ya da aile bu arada silindiyse null.
    private async Task<Guid?> LockFamilyAsync(byte[] hash, CancellationToken cancellationToken)
    {
        var familyId = await context.Set<RefreshToken>()
            .Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.FamilyId)
            .SingleOrDefaultAsync(cancellationToken);
        if (familyId is null)
        {
            return null;
        }

        var locked = await context.Database
            .SqlQuery<int>($"SELECT 1 AS \"Value\" FROM \"RefreshTokenFamilies\" WHERE \"Id\" = {familyId.Value} FOR NO KEY UPDATE")
            .ToListAsync(cancellationToken);

        return locked.Count == 0 ? null : familyId;
    }

    private void EnsureTransaction(string method)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                $"{method} needs an open transaction: its writes are saved by the unit of work and its lock is held " +
                "until commit. Call it inside IUnitOfWork.ExecuteInTransactionAsync.");
        }
    }

    private void EnsureFirstReadInTransaction(string method)
    {
        EnsureTransaction(method);
        if (context.ChangeTracker.Entries().Any())
        {
            throw new InvalidOperationException(
                $"{method} must be the first read of the unit of work: entities are already tracked, so something " +
                "was read before the lock and may be stale.");
        }
    }
}
