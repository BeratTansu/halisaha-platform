using Bunit;
using Halisaha.Web.Api;
using Halisaha.Web.Components;
using Halisaha.Web.Tests.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using MatchType = Halisaha.Web.Api.MatchType;

namespace Halisaha.Web.Tests.Shared;

/// <summary>Ortak parçalar (Dilim 13): maç kartı, durum rozeti, boş durum, yükleniyor iskeleti, hata kutusu.</summary>
public sealed class MatchComponentTests : BunitContext
{
    private static readonly Guid MatchId = Guid.Parse("7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f");

    public MatchComponentTests() =>
        Services.AddSingleton<TimeProvider>(new FixedClock(new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Card_IsOneLinkToTheMatch_WithEverythingTheListNeeds()
    {
        var card = Card(missing: 3, distance: 1.14, status: null);

        var link = card.Find("a.match-card");
        Assert.Equal($"/matches/{MatchId}", link.GetAttribute("href"));
        Assert.Equal("Bugün 20:00", card.Find(".when").TextContent);
        Assert.Equal(" · 1,1 km", card.Find("[data-distance]").TextContent);
        Assert.Equal("Arena Halısaha · Kadıköy", card.Find(".where").TextContent);
        Assert.Equal(["3 kişi eksik"], card.FindAll(".badge").Select(b => b.TextContent));
        Assert.StartsWith("Karma · 7'ye 7", card.Find(".match-card-main .muted").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Card_WithoutADistance_ShowsNone_AndAFullMatchSaysFull()
    {
        var card = Card(missing: 0, distance: null, status: null);

        Assert.Empty(card.FindAll("[data-distance]"));
        Assert.Equal("Dolu", card.Find(".badge").TextContent);
    }

    [Theory]
    [InlineData(ViewerRelation.Organizer, "Senin maçın", "badge-blue")]
    [InlineData(ViewerRelation.Participant, "Kadrodasın", "badge-green")]
    [InlineData(ViewerRelation.Invited, "Davet var", "badge-solid")]
    [InlineData(ViewerRelation.Applicant, "Başvurdun", "badge-amber")]
    public void Card_ShowsMyStatus_AsASecondBadge(ViewerRelation status, string text, string css)
    {
        var badge = Card(missing: 3, distance: null, status).FindAll(".badge")[1];

        Assert.Equal(text, badge.TextContent);
        Assert.Contains(css, badge.ClassList);
    }

    [Fact]
    public void Card_ARejectedApplicant_GetsNoBadge() =>
        Assert.Single(Card(missing: 3, distance: null, ViewerRelation.Rejected).FindAll(".badge"));

    [Theory]
    [InlineData(MatchState.Open, "Açık")]
    [InlineData(MatchState.Started, "Başladı")]
    [InlineData(MatchState.Cancelled, "İptal edildi")]
    public void StateBadge(MatchState state, string text) =>
        Assert.Equal(text, Render<StateBadge>(p => p.Add(b => b.State, state)).Find(".badge").TextContent);

    [Fact]
    public void EmptyState_OffersTheNextStep_OnlyWhenGiven()
    {
        var withAction = Render<EmptyState>(p => p
            .Add(e => e.Title, "Yakında maç yok.").Add(e => e.ActionText, "Sen aç?").Add(e => e.ActionHref, "/matches/new"));
        var without = Render<EmptyState>(p => p.Add(e => e.Title, "Geçmiş maçın yok."));

        Assert.Equal("/matches/new", withAction.Find("a.button").GetAttribute("href"));
        Assert.Empty(without.FindAll("a"));
    }

    [Fact]
    public void Skeleton_DrawsTheRows_AndTellsScreenReadersOnce()
    {
        var skeleton = Render<LoadingSkeleton>(p => p.Add(s => s.Rows, 4));

        Assert.Equal(4, skeleton.FindAll(".skeleton-row[aria-hidden=true]").Count);
        Assert.Equal("Yükleniyor…", skeleton.Find("[role=status]").TextContent);
    }

    [Fact]
    public void ErrorBox_RetryCallsBack_AndWithoutACallbackThereIsNoButton()
    {
        var retried = 0;
        var box = Render<ErrorBox>(p => p.Add(e => e.Message, "Maç doldu.").Add(e => e.OnRetry, () => retried++));

        box.Find("button").Click();

        Assert.Equal((1, "Maç doldu."), (retried, box.Find("[role=alert] p").TextContent));
        Assert.Empty(Render<ErrorBox>(p => p.Add(e => e.Message, "x")).FindAll("button"));
    }

    [Fact]
    public void Card_ShowsTheClock_AndADotForEverySpot()
    {
        var card = Card(missing: 11, distance: null, status: null);

        Assert.Equal(("Bugün", "20:00"), (card.Find(".when .day").TextContent, card.Find(".when .clock").TextContent));
        Assert.Equal((3, 11), (card.FindAll(".spots .taken").Count, card.FindAll(".spots .open").Count)); // 14 kişilik, 3 dolu
        Assert.Equal("true", card.Find(".spots").GetAttribute("aria-hidden")); // sayıyı rozet söyler
    }

    private IRenderedComponent<MatchCard> Card(int missing, double? distance, ViewerRelation? status) => Render<MatchCard>(p => p
        .Add(c => c.Id, MatchId)
        .Add(c => c.StartsAt, new DateTimeOffset(2026, 12, 4, 17, 0, 0, TimeSpan.Zero))
        .Add(c => c.Venue, "Arena Halısaha")
        .Add(c => c.District, "Kadıköy")
        .Add(c => c.MissingPlayers, missing)
        .Add(c => c.Type, MatchType.Mixed)
        .Add(c => c.Capacity, 14)
        .Add(c => c.TeamSize, 7)
        .Add(c => c.DistanceKm, distance)
        .Add(c => c.MyStatus, status));
}
