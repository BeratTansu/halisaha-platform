using Bunit;
using Halisaha.Web.Api;
using Halisaha.Web.Components;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Tests.Shared;

/// <summary>Dilim 15: sahayı çizen bileşen. Yerleri sunucu verir; bileşen konumu, rengi ve okunan cümleyi üretir.</summary>
public sealed class LineupPitchTests : BunitContext
{
    private static readonly RosterPlayer Ahmet = new("Ahmet Y.", Position.Midfielder, true, false);
    private static readonly RosterPlayer Mert = new("Mert K.", Position.Defender, false, true);

    [Fact]
    public void Mixed_TeamAIsTheBottomHalf_TeamBTheTop()
    {
        var pitch = Render(Lineup(false,
            new TeamLineup(Team.A, "1-0-0", [new LineupSlot(Position.Goalkeeper, 0, false)]),
            new TeamLineup(Team.B, "1-0-0", [new LineupSlot(Position.Goalkeeper, 1, false)])));

        Assert.Equal(["translate(175 474)", "translate(175 46)"], pitch.FindAll(".token").Select(t => t.ParentElement!.GetAttribute("transform")));
        Assert.Equal(["jersey-black", "jersey-white"], pitch.FindAll(".token").Select(t => t.ClassList.Single(c => c.StartsWith("jersey-", StringComparison.Ordinal))));
        Assert.Equal(["Takım 2 · 1-0-0", "Takım 1 · 1-0-0"], pitch.FindAll(".pitch-team").Select(t => t.TextContent)); // üstte B, altta A
        Assert.Empty(pitch.FindAll(".opponent"));
    }

    [Fact]
    public void ANamedGuest_ShowsInitialsAndName_ANamelessOneShowsPlusOne() // Dilim 17
    {
        var pitch = Render<LineupPitch>(p => p
            .Add(c => c.Lineup, Lineup(true, new TeamLineup(Team.A, "1-0-1",
                [new LineupSlot(Position.Goalkeeper, null, true, 0), new LineupSlot(Position.Forward, null, true, 1)])))
            .Add(c => c.Players, [])
            .Add(c => c.Guests, [new RosterGuest(Guid.NewGuid(), "Eren E.", Position.Goalkeeper), new RosterGuest(Guid.NewGuid(), null, null)]));

        var texts = pitch.FindAll(".token.external text").Select(t => t.TextContent).ToList();
        Assert.Equal(["EE", "Eren E.", "+1", "dışarıdan"], texts);
    }

    [Fact]
    public void WithOpponent_TheTopHalfIsTheirs_AndSaysSo()
    {
        var pitch = Render(Lineup(true, new TeamLineup(Team.A, "1-0-1", [new LineupSlot(Position.Goalkeeper, 1, false), new LineupSlot(Position.Forward, 0, false)])));

        Assert.Contains("Rakip takım", pitch.Find(".opponent").TextContent);
        Assert.Equal(["Bizim takım · 1-0-1"], pitch.FindAll(".pitch-team").Select(t => t.TextContent));
        Assert.EndsWith("Üst yarı rakip takımın.", pitch.Find("svg").GetAttribute("aria-label"));
    }

    [Fact]
    public void ALine_IsSpreadEvenly_AndNamesAreDropped_WhenItIsCrowded()
    {
        var three = Enumerable.Repeat(new LineupSlot(Position.Defender, null, false), 3).ToList();
        var six = Enumerable.Repeat(new LineupSlot(Position.Defender, null, false), 6).ToList();

        var spread = Render(Lineup(true, new TeamLineup(Team.A, "3-0-0", three)));
        var crowded = Render(Lineup(true, new TeamLineup(Team.A, "6-0-0", six)));

        Assert.Equal(["translate(87.5 360)", "translate(175 360)", "translate(262.5 360)"], spread.FindAll(".token.empty").Select(t => t.ParentElement!.GetAttribute("transform")));
        Assert.Equal(3, spread.FindAll(".token.empty text").Count);
        Assert.Empty(crowded.FindAll(".token.empty text"));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void AnEmptySpot_InvitesOnlySomeoneWhoCanJoin(bool canJoin, int invitations)
    {
        var pitch = Render<LineupPitch>(p => p
            .Add(c => c.Lineup, Lineup(true, new TeamLineup(Team.A, "0-0-1", [new LineupSlot(Position.Goalkeeper, 0, false), new LineupSlot(Position.Forward, null, false)])))
            .Add(c => c.Players, [Ahmet]).Add(c => c.CanJoin, canJoin));

        Assert.Equal(invitations, pitch.FindAll(".join").Count);
        Assert.Empty(pitch.FindAll(".token:not(.empty) .join"));
    }

    [Fact]
    public void AShirtNumber_ReplacesTheInitials_AndMyNameIsInTheWhiteBox()
    {
        var me = new RosterPlayer("Ahmet Y.", Position.Goalkeeper, true, true) { Jersey = new Jersey(JerseyColor.Red, 10) };
        var pitch = Render<LineupPitch>(p => p
            .Add(c => c.Lineup, Lineup(true, new TeamLineup(Team.A, "0-0-1", [new LineupSlot(Position.Goalkeeper, 0, false), new LineupSlot(Position.Forward, 1, false)])))
            .Add(c => c.Players, [me, Mert with { IsMe = false }]));

        Assert.Equal(["10", "MK"], pitch.FindAll(".mark").Select(m => m.TextContent));
        Assert.Single(pitch.FindAll(".me-label"));
        Assert.NotNull(pitch.Find(".token.me .me-label"));
    }

    [Theory]
    [InlineData("Ahmet Y.", "AY")]
    [InlineData("ibrahim ö.", "İÖ")]
    public void Initials_AreTurkishUpperCase(string name, string expected) => Assert.Equal(expected, LineupPitch.Initials(name));

    private IRenderedComponent<LineupPitch> Render(Lineup lineup) =>
        Render<LineupPitch>(p => p.Add(x => x.Lineup, lineup).Add(x => x.Players, [Ahmet, Mert]));

    private static Lineup Lineup(bool opponent, params TeamLineup[] teams) => new(opponent, teams);
}
