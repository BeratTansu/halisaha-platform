namespace Halisaha.Application.Abstractions.Identity;

/// <summary>Bir refresh token'ın sunulduğunda başına gelen (Dilim 11).</summary>
public enum RefreshTokenRotationStatus
{
    /// <summary>Token geçerliydi: tüketildi, aynı aileden yeni token verildi.</summary>
    Rotated,

    /// <summary>Böyle bir token yok (hiç verilmedi, bozuk ya da ailesiyle birlikte silindi).</summary>
    Unknown,

    /// <summary>Ailenin mutlak ömrü doldu.</summary>
    Expired,

    /// <summary>Aile daha önce iptal edildi (çıkış ya da tekrar kullanım).</summary>
    Revoked,

    /// <summary>
    /// Token daha önce tüketilmişti: biri onu kopyalamış olabilir. Aile bu çağrıda iptal edildi; asıl kullanıcı da
    /// hırsız da düşer (Karar 11, L1).
    /// </summary>
    Reused,
}

/// <summary>
/// Yenilemenin sonucu. Yalnızca <see cref="RefreshTokenRotationStatus.Rotated"/> kullanıcıyı ve yeni token'ı taşır;
/// geri kalanların hepsi istemciye aynı 401 olarak gider, ayrım yalnızca test ve log içindir.
/// </summary>
public sealed record RefreshTokenRotation
{
    private RefreshTokenRotation(RefreshTokenRotationStatus status, Guid userId, IssuedRefreshToken? token)
    {
        Status = status;
        UserId = userId;
        Token = token;
    }

    public RefreshTokenRotationStatus Status { get; }

    public Guid UserId { get; }

    public IssuedRefreshToken? Token { get; }

    public static RefreshTokenRotation Rotated(Guid userId, IssuedRefreshToken token) =>
        new(RefreshTokenRotationStatus.Rotated, userId, token ?? throw new ArgumentNullException(nameof(token)));

    public static RefreshTokenRotation Rejected(RefreshTokenRotationStatus status) =>
        status == RefreshTokenRotationStatus.Rotated
            ? throw new ArgumentException("A rotated result needs a user and a token.", nameof(status))
            : new(status, Guid.Empty, null);
}
