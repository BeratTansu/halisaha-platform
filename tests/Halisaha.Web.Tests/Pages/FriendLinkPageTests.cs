using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Davet bağlantısı sayfası (Dilim 26, B1): girişsiz kim eklediği görünür, giriş/kayıt buraya döner; giriş yapmışsa tek dokunuş
/// arkadaş yapar ve profile götürür; açılması tek başına bir şey yazmaz; geçersiz bağlantı tek cümle.
/// </summary>
public sealed class FriendLinkPageTests : PageTestContext
{
    private static readonly Guid Ahmet = Guid.Parse("11111111-1111-4111-8111-111111111111");

    public FriendLinkPageTests() =>
        Api.On("GET api/friend-links/tok-1", HttpStatusCode.OK, """{"ownerName":"Ahmet Y.","expiresAt":"2026-12-11T12:00:00+00:00"}""");

    private IRenderedComponent<FriendLinkPage> OpenLink(string token)
    {
        Navigation.NavigateTo($"/f/{token}");
        return Render<FriendLinkPage>(p => p.Add(x => x.Token, token));
    }

    [Fact]
    public void Anonymous_SeesWhoAndSignsInComingBackHere()
    {
        var page = OpenLink("tok-1");

        page.WaitForAssertion(() => Assert.Equal("Ahmet Y. seni Topçu Lazım'da arkadaş olarak ekliyor.", page.Find(".invite-line").TextContent));
        Assert.Equal("/login?returnUrl=%2Ff%2Ftok-1", page.Find("[data-login]").GetAttribute("href"));
        Assert.Equal("/register?returnUrl=%2Ff%2Ftok-1", page.Find("[data-register]").GetAttribute("href"));
        Assert.DoesNotContain("POST api/friend-links/tok-1/accept", Api.Routes);
    }

    [Fact]
    public void SignedIn_OneTapMakesFriends_AndOpensTheProfile()
    {
        SignIn();
        Api.On("POST api/friend-links/tok-1/accept", HttpStatusCode.OK, $$"""{"friendId":"{{Ahmet}}","displayName":"Ahmet Y.","alreadyFriends":false}""");
        var page = OpenLink("tok-1");

        page.WaitForElement("[data-accept-link]");
        Assert.DoesNotContain("POST api/friend-links/tok-1/accept", Api.Routes); // açmak arkadaş yapmaz
        Assert.Equal("Ahmet Y. ile arkadaş ol", page.Find("[data-accept-link]").TextContent);
        page.Find("[data-accept-link]").Click();

        page.WaitForAssertion(() => Assert.Equal($"/friends/{Ahmet}", CurrentPath));
    }

    [Fact]
    public void AnInvalidLink_IsOneSentence()
    {
        Api.On("GET api/friend-links/tok-2", () => FakeApi.Problem(HttpStatusCode.NotFound, "friend.link_invalid"));

        var page = OpenLink("tok-2");

        page.WaitForAssertion(() => Assert.Equal("Bu davet bağlantısı artık geçerli değil.", page.Find("[data-link-problem]").TextContent));
    }
}
