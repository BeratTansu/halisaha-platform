using Halisaha.Infrastructure.Friends;
using Microsoft.AspNetCore.DataProtection;

namespace Halisaha.Infrastructure.Tests.Friends;

/// <summary>Dilim 26: bağlantı belirteci Id'yi geri verir; bozulmuş, kırpılmış, başka anahtarlı ya da başka amaçlı belirteç vermez.</summary>
public class FriendLinkTokensTests
{
    private readonly IDataProtectionProvider _keys = new EphemeralDataProtectionProvider();

    [Fact]
    public void Issue_ThenRead_GivesTheLinkBack_EvenWhenIssuedTwice()
    {
        var tokens = new FriendLinkTokens(_keys);
        var linkId = Guid.NewGuid();

        var first = tokens.Issue(linkId);
        var second = tokens.Issue(linkId);

        Assert.True(tokens.TryRead(first, out var read1));
        Assert.True(tokens.TryRead(second, out var read2));
        Assert.Equal((linkId, linkId), (read1, read2));
        Assert.DoesNotContain('/', first + second);
        Assert.DoesNotContain('+', first + second);
    }

    [Fact]
    public void ABrokenOrForeignToken_IsRejected()
    {
        var tokens = new FriendLinkTokens(_keys);
        var token = tokens.Issue(Guid.NewGuid());
        var otherKeys = new FriendLinkTokens(new EphemeralDataProtectionProvider());
        var otherPurpose = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(
            _keys.CreateProtector("Halisaha.Identity.PasswordReset").Protect(Guid.NewGuid().ToByteArray()));

        Assert.False(tokens.TryRead(token[..^4], out _));
        Assert.False(tokens.TryRead(token[..10] + (token[10] == 'A' ? 'B' : 'A') + token[11..], out _));
        Assert.False(otherKeys.TryRead(token, out _));
        Assert.False(tokens.TryRead(otherPurpose, out _));
        Assert.False(tokens.TryRead(null, out _));
        Assert.False(tokens.TryRead("!!!", out _));
        Assert.False(tokens.TryRead(new string('A', 600), out _));
    }
}
