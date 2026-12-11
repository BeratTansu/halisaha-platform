using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>
/// Dilim 22: maç sonrası özellik puanı (N22-4), yalnızca kendi takımı (N22-7) ve maçtaki rol (N22-1). Ahmet organizatör, Mert
/// ve Emre; üçü de orta saha tercih ediyor. Kural: Ahmet A, Mert B (B'de orta saha yok), Emre A (eşit, eşit kişi: A).
/// </summary>
public class RatingAttributesTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly DateTimeOffset RatedAt = TestData.CompletedAt.AddHours(1);

    private static Match Played(bool oneTeam = false)
    {
        var match = TestData.OpenMatch();
        match.AddParticipant(Mert, TestData.Now);
        match.AddParticipant(Emre, TestData.Now.AddMinutes(1));
        if (oneTeam)
        {
            match.CompleteAsOneTeam(Ahmet, TestData.CompletedAt); // Ahmet kalede
        }
        else
        {
            match.Complete(Ahmet, TestData.CompletedAt);
        }

        match.RecordAttendance(Ahmet, Mert, Attendance.Present, TestData.CompletedAt);
        match.RecordAttendance(Ahmet, Emre, Attendance.Present, TestData.CompletedAt);
        return match;
    }

    private static List<AttributeRatingInput> Field(int value) =>
        [.. PlayerAssessment.FieldAttributes.Select(a => new AttributeRatingInput(a, value, false))];

    private static string Fails(Action action) => Assert.Throws<DomainException>(action).Code;

    // ---- N22-7: yalnızca kendi takımı ----

    [Fact]
    public void Rate_AnotherTeam_Is409_TheOwnTeamIsFine()
    {
        var match = Played();
        Assert.Equal((Team.A, Team.B, Team.A),
            (match.ParticipationOf(Ahmet)!.PlayedTeam!.Value, match.ParticipationOf(Mert)!.PlayedTeam!.Value, match.ParticipationOf(Emre)!.PlayedTeam!.Value));

        Assert.Equal("rating.not_teammate", Fails(() => RatingPolicy.Rate(match, Ahmet, Mert, 4, Field(4), [], RatedAt)));
        Assert.Equal("rating.not_teammate", Fails(() => RatingPolicy.Rate(match, Mert, Emre, 4, Field(4), [], RatedAt)));
        Assert.Equal(Emre, RatingPolicy.Rate(match, Ahmet, Emre, 4, Field(4), [], RatedAt).RateeId);
    }

    // ---- N22-4: özellikler ----

    [Fact]
    public void Rate_StoresEachAttribute_WithWhetherItWasChanged()
    {
        var attributes = Field(3);
        attributes[0] = attributes[0] with { Value = 5, Changed = true };

        var rating = RatingPolicy.Rate(Played(), Ahmet, Emre, 3, attributes, [], RatedAt);

        Assert.Equal(attributes.Select(a => (a.Attribute, a.Value, a.Changed)), rating.Attributes.Select(a => (a.Attribute, a.Value, a.Changed)));
    }

    [Fact]
    public void Rate_WhoeverWasInGoal_IsRatedOnGoalkeepingOnly()
    {
        var match = Played(oneTeam: true);

        Assert.Equal([PlayerAttribute.Goalkeeping], RatingAttributes.Expected(match, Ahmet));
        Assert.Equal(PlayerAssessment.FieldAttributes, RatingAttributes.Expected(match, Mert));
        var rating = RatingPolicy.Rate(match, Mert, Ahmet, 2, [new(PlayerAttribute.Goalkeeping, 2, false)], [], RatedAt);
        Assert.Equal(PlayerAttribute.Goalkeeping, Assert.Single(rating.Attributes).Attribute);
        Assert.Equal("rating.invalid_attributes", Fails(() => RatingPolicy.Rate(match, Emre, Ahmet, 2, Field(2), [], RatedAt)));
    }

    [Fact]
    public void Rate_AMissingOrAnExtraAttribute_Is400()
    {
        var match = Played();

        Assert.Equal("rating.invalid_attributes", Fails(() => RatingPolicy.Rate(match, Ahmet, Emre, 4, Field(4).Skip(1).ToList(), [], RatedAt)));
        Assert.Equal("rating.invalid_attributes", Fails(() => RatingPolicy.Rate(match, Ahmet, Emre, 4, [.. Field(4), new(PlayerAttribute.Goalkeeping, 4, false)], [], RatedAt)));
        Assert.Equal("rating.invalid_attributes", Fails(() => RatingPolicy.Rate(match, Ahmet, Emre, 4, [], [], RatedAt)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Rate_AnAttributeOutsideOneToFive_Is400_BeforeAnythingElse(int value)
    {
        var attributes = Field(4);
        attributes[2] = attributes[2] with { Value = value };

        // Şekil kontrolü: başka takımdan birine bile önce 400.
        Assert.Equal("rating.invalid_attributes", Fails(() => RatingPolicy.Rate(Played(), Ahmet, Mert, 4, attributes, [], RatedAt)));
    }

    [Fact]
    public void Rate_TheSameAttributeTwice_OrAnUnknownOne_Is400()
    {
        var twice = Field(4);
        twice[4] = twice[4] with { Attribute = PlayerAttribute.Pace };
        var unknown = Field(4);
        unknown[4] = unknown[4] with { Attribute = (PlayerAttribute)99 };

        Assert.Equal("rating.invalid_attributes", Fails(() => RatingPolicy.Rate(Played(), Ahmet, Emre, 4, twice, [], RatedAt)));
        Assert.Equal("rating.invalid_attributes", Fails(() => RatingPolicy.Rate(Played(), Ahmet, Emre, 4, unknown, [], RatedAt)));
    }

    [Fact]
    public void For_AMatchWithoutAPlayedLineup_AsksNothing()
    {
        Assert.Empty(RatingAttributes.For(hasPlayedLineup: false, Position.Goalkeeper));
        Assert.Equal([PlayerAttribute.Goalkeeping], RatingAttributes.For(hasPlayedLineup: true, Position.Goalkeeper));
        Assert.Equal(PlayerAssessment.FieldAttributes, RatingAttributes.For(hasPlayedLineup: true, Position.Defender));
    }

    // ---- Rol: taraf takımın kendi bakışından ----

    [Theory]
    [InlineData(Team.A, 2, 0, PlayingSide.Left)]
    [InlineData(Team.A, 2, 1, PlayingSide.Right)]
    [InlineData(Team.B, 2, 0, PlayingSide.Right)] // B ekranda aşağı oynar: ekranın solu onun sağı
    [InlineData(Team.B, 2, 1, PlayingSide.Left)]
    [InlineData(Team.A, 3, 1, PlayingSide.Center)]
    [InlineData(Team.A, 3, 2, PlayingSide.Right)]
    [InlineData(Team.A, 1, 0, PlayingSide.Center)]
    [InlineData(Team.A, 4, 1, PlayingSide.Left)]
    [InlineData(Team.A, 4, 2, PlayingSide.Right)]
    public void SideOf_TheLinesPlaces_FromTheTeamsOwnView(Team team, int defenders, int order, PlayingSide side)
    {
        Assert.Equal(side, PlayedRoles.SideOf(team, new Formation(defenders, 1, 1), Position.Defender, order));
    }

    [Fact]
    public void SideOf_TheGoalkeeper_IsCenter()
    {
        Assert.Equal(PlayingSide.Center, PlayedRoles.SideOf(Team.B, new Formation(2, 2, 2), Position.Goalkeeper, 0));
    }
}
