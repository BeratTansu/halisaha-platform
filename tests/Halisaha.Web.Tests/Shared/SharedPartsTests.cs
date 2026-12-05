using Bunit;
using Halisaha.Web.Api;
using Halisaha.Web.Components;
using Halisaha.Web.Matches;

namespace Halisaha.Web.Tests.Shared;

/// <summary>Dilim 15: tasarımın ortak parçaları (geri bağlantısı, simge) ve rozet renginin anlamı.</summary>
public sealed class SharedPartsTests : BunitContext
{
    [Fact]
    public void BackLink_WithAnAddress_IsALink_WithoutOne_GoesBackInHistory()
    {
        var link = Render<BackLink>(p => p.Add(x => x.Href, "/matches/1").Add(x => x.Text, "Maça dön"));
        var history = Render<BackLink>();

        Assert.Equal(("/matches/1", "Maça dön"), (link.Find("a.back").GetAttribute("href"), link.Find("a.back").TextContent));
        Assert.Equal(("history.back()", "Geri"), (history.Find("button.back").GetAttribute("onclick"), history.Find("button.back").TextContent));
    }

    [Fact]
    public void AnIcon_IsDecoration_ScreenReadersSkipIt()
    {
        var icon = Render<Icon>(p => p.Add(x => x.Name, "phone"));

        Assert.Equal("true", icon.Find("svg").GetAttribute("aria-hidden"));
        Assert.NotEmpty(icon.FindAll("svg path"));
    }

    [Theory]
    [InlineData(MatchState.Open, "badge-green")]
    [InlineData(MatchState.Full, "badge-gray")]
    [InlineData(MatchState.Cancelled, "badge-red")]
    [InlineData(MatchState.Completed, "badge-gray")]
    public void StateColours_KeepTheSolidColourForYourMoveOnly(MatchState state, string css) =>
        Assert.Equal(css, MatchText.StateClass(state));
}
