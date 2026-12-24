using System.Net;
using Halisaha.Web.Api;
using Halisaha.Web.Matches;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Matches;

/// <summary>Maç ekranlarının Türkçe metinleri: saat yerel saat diliminde, gün adları kültür verisinden bağımsız.</summary>
public sealed class MatchTextTests
{
    // ---- Takım dengeleme (Dilim 18) ----

    private static BalancePreview Preview(int keepersA, int keepersB, string formationA = "3-2-1", string formationB = "2-3-1") => new(
        new MatchRoster([], 0, new Lineup(false, [new TeamLineup(Team.B, formationB, []), new TeamLineup(Team.A, formationA, [])])),
        DifferencePercent: 3, keepersA, keepersB, Moved: 0);

    [Theory]
    [InlineData(1, 1, "Güç farkı %3 · Her takımda 1 kaleci · Hatlar 3-2-1 / 2-3-1")]
    [InlineData(0, 0, "Güç farkı %3 · Kaleci yok · Hatlar 3-2-1 / 2-3-1")]
    [InlineData(1, 0, "Güç farkı %3 · Kaleciler 1 – 0 · Hatlar 3-2-1 / 2-3-1")]
    public void BalanceSummary_IsTeamLevel_Team1First(int keepersA, int keepersB, string expected) =>
        Assert.Equal(expected, MatchText.BalanceSummary(Preview(keepersA, keepersB)));

    [Theory]
    [InlineData(0, "Kimse takım değiştirmiyor: takımlar zaten dengeli.")]
    [InlineData(4, "4 kişi takım değiştiriyor.")]
    public void Moved_SaysHowManyChangeTeams(int moved, string expected) => Assert.Equal(expected, MatchText.Moved(moved));

    // Cuma 4 Aralık 2026, 15:00 İstanbul.
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero));

    [Theory]
    [InlineData("2026-12-04T17:00:00+00:00", "Bugün 20:00")]       // API UTC verir, kullanıcı 20:00 görür
    [InlineData("2026-12-04T20:59:00+00:00", "Bugün 23:59")]
    [InlineData("2026-12-04T21:30:00+00:00", "Yarın 00:30")]       // UTC'de hâlâ 4 Aralık, İstanbul'da 5 Aralık
    [InlineData("2026-12-03T18:00:00+00:00", "Dün 21:00")]
    [InlineData("2026-12-05T21:00:00+00:00", "Paz 6 Ara · 00:00")] // gün adı da yerel tarihten
    [InlineData("2026-12-12T16:00:00+00:00", "Cmt 12 Ara · 19:00")]
    [InlineData("2027-01-08T17:00:00+00:00", "8 Oca 2027 · 20:00")]
    public void When_IsInTheUsersTimeZone(string startsAt, string expected) =>
        Assert.Equal(expected, MatchText.When(DateTimeOffset.Parse(startsAt, System.Globalization.CultureInfo.InvariantCulture), Clock));

    [Fact]
    public void When_TodayIsTheUsersToday_NotUtcs()
    {
        // 5 Aralık 00:30 İstanbul = 4 Aralık 21:30 UTC. Kullanıcı için "bugün" 5 Aralık.
        var justAfterMidnight = new FixedClock(new DateTimeOffset(2026, 12, 4, 21, 30, 0, TimeSpan.Zero));

        Assert.Equal("Bugün 20:00", MatchText.When(new DateTimeOffset(2026, 12, 5, 17, 0, 0, TimeSpan.Zero), justAfterMidnight));
        Assert.Equal("Dün 20:00", MatchText.When(new DateTimeOffset(2026, 12, 4, 17, 0, 0, TimeSpan.Zero), justAfterMidnight));
    }

    [Fact]
    public void When_EveryWeekdayHasItsTurkishShortName()
    {
        // 7–13 Aralık 2026, Pazartesi'den Pazar'a; hepsi "bugün/yarın/dün" değil.
        var names = Enumerable.Range(7, 7)
            .Select(day => MatchText.When(new DateTimeOffset(2026, 12, day, 9, 0, 0, TimeSpan.Zero), Clock).Split(' ')[0]);

        Assert.Equal(["Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz"], names);
    }

    [Theory]
    [InlineData("2026-12-04T17:00:00+00:00", "Bugün", " ", "20:00")]
    [InlineData("2026-12-07T17:00:00+00:00", "Pzt 7 Ara", " · ", "20:00")]
    [InlineData("2027-01-09T17:00:00+00:00", "9 Oca 2027", " · ", "20:00")]
    public void WhenParts_SplitTheDayFromTheClock_AndJoinBackToWhen(string startsAt, string day, string separator, string time)
    {
        var at = DateTimeOffset.Parse(startsAt, System.Globalization.CultureInfo.InvariantCulture);

        var parts = MatchText.WhenParts(at, Clock);

        Assert.Equal((day, separator, time), parts);
        Assert.Equal(MatchText.When(at, Clock), parts.Day + parts.Separator + parts.Time);
    }

    [Theory]
    [InlineData(1.1, "1,1 km")]
    [InlineData(0.04, "100 m'den yakın")]
    [InlineData(0.1, "0,1 km")]
    [InlineData(12, "12,0 km")]
    public void Distance_UsesTheTurkishDecimalComma(double km, string expected) => Assert.Equal(expected, MatchText.Distance(km));

    [Theory]
    [InlineData(350, "Kişi başı 350 TL")]
    [InlineData(1250, "Kişi başı 1.250 TL")]
    public void Price_IsPerPlayer(int lira, string expected) => Assert.Equal(expected, MatchText.Price(lira));

    [Theory]
    [InlineData(3, "3 kişi eksik")]
    [InlineData(1, "1 kişi eksik")]
    [InlineData(0, "Dolu")]
    public void Missing(int missing, string expected) => Assert.Equal(expected, MatchText.Missing(missing));

    [Fact]
    public void EveryFitReason_HasATurkishLabel() // Dilim 20: yeni gerekçe eklenirse etiketsiz kalmasın
    {
        var labels = Enum.GetValues<FitReason>().Select(MatchText.Reason).ToList();

        Assert.All(labels, label => Assert.DoesNotMatch("^[A-Za-z]+$", label));
        Assert.Equal(labels.Count, labels.Distinct().Count());
        Assert.Equal("Kaleci lazım", MatchText.Reason(FitReason.GoalkeeperNeeded));
    }

    [Theory]
    [InlineData(ViewerRelation.Organizer, "Senin maçın")]
    [InlineData(ViewerRelation.Participant, "Kadrodasın")]
    [InlineData(ViewerRelation.Invited, "Davet var")]
    [InlineData(ViewerRelation.Applicant, "Başvurdun")]
    [InlineData(ViewerRelation.Rejected, null)] // reddedilene rozet yok
    [InlineData(ViewerRelation.None, null)]
    [InlineData(null, null)]
    public void Relation(ViewerRelation? relation, string? expected) => Assert.Equal(expected, MatchText.Relation(relation));

    [Fact]
    public void EveryState_HasATurkishName() =>
        Assert.All(Enum.GetValues<MatchState>(), s => Assert.NotEqual(s.ToString(), MatchText.State(s)));

    [Fact]
    public void Problem_PicksTheTurkishTextByCode_NeverTheServersMessage()
    {
        var full = new ApiError(HttpStatusCode.Conflict, "match.full", new Dictionary<string, string[]>());
        var unknown = new ApiError(HttpStatusCode.Conflict, "something.new", new Dictionary<string, string[]>());

        Assert.Equal("Maç doldu.", MatchText.Problem(false, full));
        Assert.Equal("Bir şeyler ters gitti. Tekrar dene.", MatchText.Problem(false, unknown));
        Assert.StartsWith("Sunucuya ulaşılamadı", MatchText.Problem(true, null));
    }

    [Theory]
    [InlineData(2, "2'ye 2")]
    [InlineData(3, "3'e 3")]
    [InlineData(5, "5'e 5")]
    [InlineData(6, "6'ya 6")]
    [InlineData(7, "7'ye 7")]
    [InlineData(8, "8'e 8")]
    [InlineData(9, "9'a 9")]
    [InlineData(10, "10'a 10")]
    [InlineData(11, "11'e 11")]
    public void Size_IsSaidTheTurkishWay(int teamSize, string expected) => Assert.Equal(expected, MatchText.Size(teamSize));

    [Theory]
    [InlineData("lineup.roster_changed", "Sen düzenlerken kadro değişti. Saha yeniden yüklendi; düzeni bir daha kaydet.")]
    [InlineData("match.organizer_cannot_be_removed", "Kendini kadrodan çıkaramazsın; maçı iptal edebilirsin.")]
    [InlineData("match.participant_not_found", "Bu oyuncu artık kadroda değil.")]
    public void TheOrganizersLineupErrors_AreTurkish(string code, string expected) =>
        Assert.Equal(expected, MatchText.ManageProblem(false, new ApiError(HttpStatusCode.Conflict, code, new Dictionary<string, string[]>())));

    [Fact]
    public void ARemovedPlayersApplication_SaysWhy() =>
        Assert.Equal("Organizatör seni bu maçın kadrosundan çıkardı; yeniden başvuramazsın.",
            MatchText.Problem(false, new ApiError(HttpStatusCode.Conflict, "request.removed_before", new Dictionary<string, string[]>())));

    // Dilim 22: adsız +1 "Ahmet Y.'nin +1'i". Ek ünlü uyumuyla; kısaltma harfin adıyla okunur ("ye", "a").
    [Theory]
    [InlineData("Ahmet", "Ahmet'in")]
    [InlineData("Ayşe", "Ayşe'nin")]
    [InlineData("Burak", "Burak'ın")]
    [InlineData("Oğuz", "Oğuz'un")]
    [InlineData("Ömür", "Ömür'ün")]
    [InlineData("Ali", "Ali'nin")]
    [InlineData("Duru", "Duru'nun")]
    [InlineData("Ahmet Y.", "Ahmet Y.'nin")]
    [InlineData("Mert A.", "Mert A.'nın")]
    [InlineData("Can Ö.", "Can Ö.'nün")]
    [InlineData("Işık", "Işık'ın")]
    public void Possessive_FollowsVowelHarmony(string name, string expected) => Assert.Equal(expected, MatchText.Possessive(name));

    [Fact]
    public void MvpName_MemberNamedPlusOneAndUnnamedPlusOne()
    {
        Assert.Equal("Mert K.", MatchText.MvpName("Mert K.", isGuest: false, "Ahmet Y."));
        Assert.Equal("Eren E. (+1)", MatchText.MvpName("Eren E.", isGuest: true, "Ahmet Y."));
        Assert.Equal("Ahmet Y.'nin +1'i", MatchText.MvpName(null, isGuest: true, "Ahmet Y."));
    }

    [Fact]
    public void PlayedRole_IsLowerCaseTurkish()
    {
        Assert.Equal("defans · sağ", MatchText.PlayedRole(Halisaha.Web.Forms.Position.Defender, Halisaha.Web.Forms.PlayingSide.Right));
        Assert.Equal("orta saha · orta", MatchText.PlayedRole(Halisaha.Web.Forms.Position.Midfielder, Halisaha.Web.Forms.PlayingSide.Center));
    }

}
