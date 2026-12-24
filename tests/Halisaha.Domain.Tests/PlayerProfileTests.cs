using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace Halisaha.Domain.Tests;

public class PlayerProfileTests
{
    [Fact]
    public void Create_WithValidData_SetsAllFields()
    {
        // Arrange
        var userId = Guid.NewGuid();

        // Act
        var profile = new PlayerProfile(userId, Position.Goalkeeper, 34001);

        // Assert
        Assert.Equal(userId, profile.UserId);
        Assert.Equal(Position.Goalkeeper, profile.PreferredPosition);
        Assert.Equal(MatchRules.ProvisionalSkillLevel, profile.SkillLevel); // Dilim 22: kayıt seviye sormaz
        Assert.Equal(34001, profile.PreferredDistrictId);
    }

    [Fact]
    public void Create_WithEmptyUserId_Throws()
    {
        // Arrange
        var userId = Guid.Empty;

        // Act + Assert
        var ex = Assert.Throws<DomainException>(() => new PlayerProfile(userId, Position.Goalkeeper, 34001));
        Assert.Equal("profile.user_required", ex.Code);
    }

    // 0 and 99 have no label in the Position enum, so both must be rejected.
    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public void Create_WithUndefinedPosition_Throws(int position)
    {
        // Arrange
        var userId = Guid.NewGuid();

        // Act + Assert
        var ex = Assert.Throws<DomainException>(() => new PlayerProfile(userId, (Position)position, 34001));
        Assert.Equal("profile.invalid_position", ex.Code);
    }

    // A failed update must not leave the profile half-changed ("check first, then change").
    [Fact]
    public void Update_WithInvalidSecondLine_LeavesProfileUnchanged()
    {
        // Arrange
        var profile = new PlayerProfile(Guid.NewGuid(), Position.Goalkeeper, 34001);

        // Act
        Assert.Throws<DomainException>(() => profile.Update(Position.Forward, PlayingSide.Left, Position.Forward, 6001));

        // Assert
        Assert.Equal(Position.Goalkeeper, profile.PreferredPosition);
        Assert.Equal(PlayingSide.Any, profile.Side);
        Assert.Equal(34001, profile.PreferredDistrictId);
    }
}

/// <summary>Kısa kayıtta sorulmayan pozisyon (Dilim 37).</summary>
public sealed class ProfileWithoutPositionTests
{
    [Fact]
    public void ItIsNotChosen_UntilThePlayerChooses()
    {
        var profile = Halisaha.Domain.Entities.PlayerProfile.WithoutPosition(Guid.NewGuid(), 34);
        Assert.False(profile.PositionChosen);

        profile.ChoosePosition(Halisaha.Domain.Enums.Position.Goalkeeper);

        Assert.Equal((true, Halisaha.Domain.Enums.Position.Goalkeeper), (profile.PositionChosen, profile.PreferredPosition));
    }

    [Fact]
    public void AnUnknownPosition_IsRefused_AndStaysUnchosen()
    {
        var profile = Halisaha.Domain.Entities.PlayerProfile.WithoutPosition(Guid.NewGuid(), 34);

        Assert.ThrowsAny<Halisaha.Domain.Common.DomainException>(() => profile.ChoosePosition((Halisaha.Domain.Enums.Position)99));

        Assert.False(profile.PositionChosen);
    }
}
