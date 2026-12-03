using Halisaha.Application.Abstractions.Identity;
using Halisaha.Infrastructure.Authentication.RefreshTokens;
using Halisaha.Infrastructure.Tests.TestData;

namespace Halisaha.Infrastructure.Tests.Authentication;

/// <summary>
/// Oturum kuralları veritabanısız (Dilim 11): sıra iptal → süre → tekrar kullanım → yenileme. Kilidin ve kaydın
/// gerçek PostgreSQL'deki hâli RefreshTokenStoreTests ve RefreshTokenConcurrencyTests'te.
/// </summary>
public sealed class RefreshTokenFamilyTests
{
    private static readonly Guid Ahmet = Guid.NewGuid();
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    [Fact]
    public void Start_EndsAfterTheLifetime_FromTheStartMoment()
    {
        var family = RefreshTokenFamily.Start(Ahmet, TestClock.Now, Lifetime);

        Assert.Equal(Ahmet, family.UserId);
        Assert.Equal(TestClock.Now, family.CreatedAt);
        Assert.Equal(TestClock.Now + Lifetime, family.ExpiresAt);
        Assert.False(family.IsRevoked);
    }

    [Fact]
    public void Start_RejectsAnEmptyUserAndANonPositiveLifetime()
    {
        Assert.Throws<ArgumentException>(() => RefreshTokenFamily.Start(Guid.Empty, TestClock.Now, Lifetime));
        Assert.Throws<ArgumentOutOfRangeException>(() => RefreshTokenFamily.Start(Ahmet, TestClock.Now, TimeSpan.Zero));
    }

    [Fact]
    public void Rotate_FreshToken_ConsumesIt_AndIssuesANewTokenOfTheSameFamily()
    {
        var family = RefreshTokenFamily.Start(Ahmet, TestClock.Now, Lifetime);
        var (first, firstValue) = RefreshToken.Issue(family.Id, TestClock.Now);
        var later = TestClock.Now.AddMinutes(15);

        var status = family.Rotate(first, later, out var next);

        Assert.Equal(RefreshTokenRotationStatus.Rotated, status);
        Assert.Equal(later, first.ConsumedAt);
        Assert.NotNull(next);
        var (nextToken, nextValue) = next.Value;
        Assert.Equal(family.Id, nextToken.FamilyId);
        Assert.False(nextToken.IsConsumed);
        Assert.NotEqual(firstValue, nextValue);
        Assert.Equal(RefreshTokenSecret.Hash(nextValue), nextToken.TokenHash);
    }

    [Fact]
    public void Rotate_ConsumedToken_IsReuse_AndRevokesTheWholeFamily()
    {
        // Mert'in eski token'ı (Ahmet onu zaten kullandı) tekrar geliyor: biri kopyalamış olabilir.
        var family = RefreshTokenFamily.Start(Ahmet, TestClock.Now, Lifetime);
        var (first, _) = RefreshToken.Issue(family.Id, TestClock.Now);
        family.Rotate(first, TestClock.Now.AddMinutes(1), out _);

        var status = family.Rotate(first, TestClock.Now.AddMinutes(2), out var next);

        Assert.Equal(RefreshTokenRotationStatus.Reused, status);
        Assert.Null(next);
        Assert.Equal(TestClock.Now.AddMinutes(2), family.RevokedAt);
        Assert.Equal(RefreshTokenRevocation.Reuse, family.RevocationReason);
    }

    [Fact]
    public void Rotate_InARevokedFamily_IsRevoked_AndChangesNothing()
    {
        var family = RefreshTokenFamily.Start(Ahmet, TestClock.Now, Lifetime);
        var (token, _) = RefreshToken.Issue(family.Id, TestClock.Now);
        family.Revoke(TestClock.Now.AddMinutes(1), RefreshTokenRevocation.Logout);

        var status = family.Rotate(token, TestClock.Now.AddMinutes(2), out var next);

        Assert.Equal(RefreshTokenRotationStatus.Revoked, status);
        Assert.Null(next);
        Assert.False(token.IsConsumed);
        Assert.Equal(RefreshTokenRevocation.Logout, family.RevocationReason);
    }

    [Fact]
    public void Rotate_AtTheExpiryMoment_IsExpired_ButOneTickBefore_Rotates()
    {
        var family = RefreshTokenFamily.Start(Ahmet, TestClock.Now, Lifetime);
        var (atExpiry, _) = RefreshToken.Issue(family.Id, TestClock.Now);
        var (beforeExpiry, _) = RefreshToken.Issue(family.Id, TestClock.Now);

        Assert.Equal(RefreshTokenRotationStatus.Expired, family.Rotate(atExpiry, family.ExpiresAt, out var none));
        Assert.Null(none);
        Assert.False(atExpiry.IsConsumed);

        Assert.Equal(RefreshTokenRotationStatus.Rotated, family.Rotate(beforeExpiry, family.ExpiresAt.AddTicks(-1), out _));
    }

    [Fact]
    public void Rotate_ConsumedTokenOfAnExpiredFamily_IsExpired_AndDoesNotRevoke()
    {
        // Süre kontrolü tekrar kullanımdan önce: bitmiş oturumun eski token'ı alarm değil.
        var family = RefreshTokenFamily.Start(Ahmet, TestClock.Now, Lifetime);
        var (token, _) = RefreshToken.Issue(family.Id, TestClock.Now);
        family.Rotate(token, TestClock.Now.AddMinutes(1), out _);

        Assert.Equal(RefreshTokenRotationStatus.Expired, family.Rotate(token, family.ExpiresAt, out _));
        Assert.False(family.IsRevoked);
    }

    [Fact]
    public void Rotate_TokenOfAnotherFamily_Throws()
    {
        var family = RefreshTokenFamily.Start(Ahmet, TestClock.Now, Lifetime);
        var other = RefreshTokenFamily.Start(Ahmet, TestClock.Now, Lifetime);
        var (foreign, _) = RefreshToken.Issue(other.Id, TestClock.Now);

        Assert.Throws<ArgumentException>(() => family.Rotate(foreign, TestClock.Now, out _));
    }

    [Fact]
    public void Revoke_Twice_KeepsTheFirstMomentAndReason()
    {
        var family = RefreshTokenFamily.Start(Ahmet, TestClock.Now, Lifetime);

        family.Revoke(TestClock.Now.AddMinutes(1), RefreshTokenRevocation.Logout);
        family.Revoke(TestClock.Now.AddMinutes(2), RefreshTokenRevocation.Reuse);

        Assert.Equal(TestClock.Now.AddMinutes(1), family.RevokedAt);
        Assert.Equal(RefreshTokenRevocation.Logout, family.RevocationReason);
    }

    [Fact]
    public void Secret_Is43UrlSafeCharacters_DifferentEachTime_AndItsHashIsSha256()
    {
        var first = RefreshTokenSecret.Generate();
        var second = RefreshTokenSecret.Generate();

        Assert.Equal(43, first.Length); // 32 bayt, Base64Url, dolgusuz
        Assert.Matches("^[A-Za-z0-9_-]+$", first);
        Assert.NotEqual(first, second);
        Assert.Equal(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(first)), RefreshTokenSecret.Hash(first));
        Assert.Equal(RefreshTokenSecret.Hash(first), RefreshTokenSecret.Hash(first));
    }

    [Fact]
    public void IssuedToken_DoesNotPrintItsValue()
    {
        var issued = new IssuedRefreshToken("gizli-deger", TestClock.Now);

        Assert.DoesNotContain("gizli-deger", issued.ToString(), StringComparison.Ordinal);
    }
}
