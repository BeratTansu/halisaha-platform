using Halisaha.Web.Api;
using Halisaha.Web.Forms;
using Halisaha.Web.Matches;

namespace Halisaha.Web.Tests.Matches;

/// <summary>Dilim 16: ekrandaki taslak saha. Kural sunucuda; taslak yalnızca yerleri değiştirir ve kaydedilecek düzeni çıkarır.</summary>
public sealed class LineupDraftTests
{
    private static readonly Guid Ahmet = Guid.Parse("a1a1a1a1-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("a1a1a1a1-0000-4000-8000-000000000002");

    private static readonly IReadOnlyList<RosterPlayer> Players =
        [new("Ahmet Y.", Position.Midfielder, true, true, null, Ahmet), new("Mert K.", Position.Goalkeeper, false, false, null, Mert)];

    // 5'e 5 karma: A'da kaleci Ahmet ve orta sahada bir dışarıdan; B'de kaleci Mert.
    private static LineupDraft Draft() => LineupDraft.From(new Lineup(false,
        [
            new TeamLineup(Team.A, "2-1-1", [Slot(Position.Goalkeeper, 0), Slot(Position.Defender), Slot(Position.Defender), External(Position.Midfielder), Slot(Position.Forward)]),
            new TeamLineup(Team.B, "2-1-1", [Slot(Position.Goalkeeper, 1), Slot(Position.Defender), Slot(Position.Defender), Slot(Position.Midfielder), Slot(Position.Forward)]),
        ], IsManual: false, Formations: ["2-1-1", "1-2-1", "1-1-2"]));

    private static LineupSlot Slot(Position line, int? player = null) => new(line, player, false);

    private static LineupSlot External(Position line) => new(line, null, true);

    [Fact]
    public void TapAPlayer_ThenAPlace_MovesHim_AndTheDraftIsDirty()
    {
        var draft = Draft();

        draft.Tap(new SlotRef(Team.B, 0));
        Assert.Equal(new SlotRef(Team.B, 0), draft.Selected);
        draft.Tap(new SlotRef(Team.A, 2));

        Assert.Null(draft.Selected);
        Assert.True(draft.Dirty);
        Assert.Equal((Position.Defender, 1), (draft.SlotAt(new SlotRef(Team.A, 2)).Line, draft.SlotAt(new SlotRef(Team.A, 2)).Player!.Value));
        Assert.Null(draft.SlotAt(new SlotRef(Team.B, 0)).Player); // eski yeri boş kaldı
    }

    [Fact]
    public void OntoAnotherPlayer_TheySwap_EachTakesTheOthersLine()
    {
        var draft = Draft();

        draft.Move(new SlotRef(Team.A, 0), new SlotRef(Team.B, 0));

        Assert.Equal((1, Position.Goalkeeper), (draft.SlotAt(new SlotRef(Team.A, 0)).Player!.Value, draft.SlotAt(new SlotRef(Team.A, 0)).Line));
        Assert.Equal(0, draft.SlotAt(new SlotRef(Team.B, 0)).Player);
    }

    [Fact]
    public void AnEmptyPlace_IsNotSelected_ASecondTapOnTheSamePlayerLetsGo()
    {
        var draft = Draft();

        draft.Tap(new SlotRef(Team.A, 1));
        Assert.Null(draft.Selected);

        draft.Tap(new SlotRef(Team.A, 0));
        draft.Tap(new SlotRef(Team.A, 0));
        Assert.Null(draft.Selected);
        Assert.False(draft.Dirty);
    }

    [Fact]
    public void AGuest_IsSelectedAndMoved_LikeAPlayer() // Dilim 17, "+1" kararı A
    {
        var draft = Draft();

        draft.Tap(new SlotRef(Team.A, 3)); // +1 orta sahada
        Assert.Equal(new SlotRef(Team.A, 3), draft.Selected);
        draft.Tap(new SlotRef(Team.A, 1)); // defansın soluna

        Assert.True(draft.SlotAt(new SlotRef(Team.A, 1)).External);
        Assert.Equal(Position.Defender, draft.SlotAt(new SlotRef(Team.A, 1)).Line);
        Assert.False(draft.SlotAt(new SlotRef(Team.A, 3)).External);
        Assert.True(draft.Dirty);
    }

    [Fact]
    public void GuestPlacements_CarryTheGuestsId_AndSkipAGuestWithoutOne()
    {
        var eren = Guid.Parse("e1e1e1e1-0000-4000-8000-000000000001");
        var draft = LineupDraft.From(new Lineup(true,
            [new TeamLineup(Team.A, "1-1-1", [Slot(Position.Goalkeeper, 0), new LineupSlot(Position.Defender, null, true, 0), new LineupSlot(Position.Midfielder, null, true, 1), Slot(Position.Forward)])]));

        draft.Move(new SlotRef(Team.A, 1), new SlotRef(Team.A, 3)); // Eren forvete

        var placements = draft.GuestPlacements([new RosterGuest(eren, "Eren E.", null), new RosterGuest(Guid.Empty, null, null)]);
        Assert.Equal([new GuestPlacement(eren, Team.A, Position.Forward, 0)], placements);
    }

    [Fact]
    public void ANewFormation_KeepsEveryoneOnThePitch_InTheirLineWhenThereIsRoom()
    {
        var draft = Draft();
        draft.Move(new SlotRef(Team.A, 0), new SlotRef(Team.A, 1)); // Ahmet defansın solunda
        draft.Move(new SlotRef(Team.B, 0), new SlotRef(Team.A, 2)); // Mert defansın sağında

        draft.SetFormation(Team.A, "1-2-1"); // defansta tek yer: Mert sığmaz; kale ve orta saha eşit uzakta, eşitse geriye (sunucunun kuralı gibi)

        var a = draft.ToLineup().Teams.Single(t => t.Team == Team.A);
        Assert.Equal("1-2-1", a.Formation);
        Assert.Equal(5, a.Slots.Count);
        Assert.Equal([Position.Goalkeeper, Position.Defender], a.Slots.Where(s => s.Player is not null).Select(s => s.Line));
        Assert.Single(a.Slots, s => s.External);
    }

    [Fact]
    public void Placements_GiveEachPlayersTeamLineAndOrder_ExternalsAreLeftToTheServer()
    {
        var draft = Draft();
        draft.Move(new SlotRef(Team.B, 0), new SlotRef(Team.A, 2));

        Assert.Equal(
            [new LineupPlacement(Ahmet, Team.A, Position.Goalkeeper, 0), new LineupPlacement(Mert, Team.A, Position.Defender, 1)],
            draft.Placements(Players));
    }
}
