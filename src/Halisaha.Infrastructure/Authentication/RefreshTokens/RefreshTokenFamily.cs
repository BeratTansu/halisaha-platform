using Halisaha.Application.Abstractions.Identity;

namespace Halisaha.Infrastructure.Authentication.RefreshTokens;

/// <summary>Ailenin neden iptal edildiği. Yalnızca teşhis içindir; istemci her iptalde aynı 401'i görür.</summary>
internal enum RefreshTokenRevocation
{
    Logout = 1,
    Reuse = 2,

    /// <summary>Dilim 17: parola değişti, diğer cihazların oturumları kapandı.</summary>
    PasswordChanged = 3,

    /// <summary>Dilim 17: hesap silindi, bütün oturumlar kapandı.</summary>
    AccountDeleted = 4,
}

/// <summary>
/// Bir oturum: girişte başlar, her yenilemede yeni bir token alır (Dilim 11, Karar 11 L1). Bitiş anı başta bellidir
/// ve yenileme onu uzatmaz (mutlak ömür: sonsuz oturum yok). Kurallar bu sınıfta, veritabanından bağımsız; kilit ve
/// kayıt <see cref="RefreshTokenStore"/>'un işi.
/// </summary>
internal sealed class RefreshTokenFamily
{
    // EF için.
    private RefreshTokenFamily()
    {
    }

    private RefreshTokenFamily(Guid userId, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public RefreshTokenRevocation? RevocationReason { get; private set; }

    public bool IsRevoked => RevokedAt is not null;

    public static RefreshTokenFamily Start(Guid userId, DateTimeOffset now, TimeSpan lifetime)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A session cannot be started for an empty user id.", nameof(userId));
        }

        if (lifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(lifetime), lifetime, "A session lifetime must be positive.");
        }

        return new RefreshTokenFamily(userId, now, now + lifetime);
    }

    /// <summary>
    /// Sunulan token'a kuralı uygular. Sıra: iptal → süre → tekrar kullanım → yenileme. İptal edilmiş ya da süresi
    /// dolmuş ailede hiçbir şey değişmez. Tüketilmiş token tekrar gelirse aile iptal edilir. Geçerli token tüketilir ve
    /// aynı aileden yeni token döner (yalnızca bu durumda <paramref name="next"/> dolu).
    /// </summary>
    public RefreshTokenRotationStatus Rotate(
        RefreshToken presented, DateTimeOffset now, out (RefreshToken Token, string Value)? next)
    {
        ArgumentNullException.ThrowIfNull(presented);
        if (presented.FamilyId != Id)
        {
            throw new ArgumentException($"Refresh token {presented.Id} does not belong to family {Id}.", nameof(presented));
        }

        next = null;

        if (IsRevoked)
        {
            return RefreshTokenRotationStatus.Revoked;
        }

        // Bitiş anı dahil değil: ExpiresAt'te oturum bitmiştir (JWT exp ile aynı yorum).
        if (now >= ExpiresAt)
        {
            return RefreshTokenRotationStatus.Expired;
        }

        if (presented.IsConsumed)
        {
            Revoke(now, RefreshTokenRevocation.Reuse);
            return RefreshTokenRotationStatus.Reused;
        }

        presented.Consume(now);
        next = RefreshToken.Issue(Id, now);
        return RefreshTokenRotationStatus.Rotated;
    }

    /// <summary>İptal tekrarlanabilir; ilk iptalin zamanı ve nedeni korunur.</summary>
    public void Revoke(DateTimeOffset now, RefreshTokenRevocation reason)
    {
        if (IsRevoked)
        {
            return;
        }

        RevokedAt = now;
        RevocationReason = reason;
    }
}
