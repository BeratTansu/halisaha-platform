using Halisaha.Application.Abstractions.Friends;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Dilim 26: belirteç = Id'nin metni (şifreleme Infrastructure testlerinde).</summary>
public sealed class FakeFriendLinkTokens : IFriendLinkTokens
{
    public string Issue(Guid linkId) => linkId.ToString("N");

    public bool TryRead(string? token, out Guid linkId) => Guid.TryParseExact(token, "N", out linkId);
}
