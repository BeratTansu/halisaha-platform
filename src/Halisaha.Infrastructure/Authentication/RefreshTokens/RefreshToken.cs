namespace Halisaha.Infrastructure.Authentication.RefreshTokens;

/// <summary>
/// Bir ailenin tek kullanımlık token'ı (Dilim 11). Düz değer burada tutulmaz, yalnızca özeti. Tüketilen token
/// silinmez: ailenin ömrü boyunca durur, çünkü tekrar gelirse tanınması gerekir (tekrar kullanım tespiti).
/// </summary>
internal sealed class RefreshToken
{
    // EF için.
    private RefreshToken()
    {
        TokenHash = [];
    }

    private RefreshToken(Guid familyId, byte[] tokenHash, DateTimeOffset createdAt)
    {
        Id = Guid.NewGuid();
        FamilyId = familyId;
        TokenHash = tokenHash;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid FamilyId { get; private set; }

    public byte[] TokenHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Boşsa token kullanılmamıştır.</summary>
    public DateTimeOffset? ConsumedAt { get; private set; }

    public bool IsConsumed => ConsumedAt is not null;

    /// <summary>Yeni token ve istemciye bir kez verilecek düz değeri. Düz değer bundan sonra hiçbir yerde durmaz.</summary>
    public static (RefreshToken Token, string Value) Issue(Guid familyId, DateTimeOffset now)
    {
        var value = RefreshTokenSecret.Generate();
        return (new RefreshToken(familyId, RefreshTokenSecret.Hash(value), now), value);
    }

    internal void Consume(DateTimeOffset now)
    {
        if (IsConsumed)
        {
            throw new InvalidOperationException($"Refresh token {Id} has already been consumed.");
        }

        ConsumedAt = now;
    }
}
