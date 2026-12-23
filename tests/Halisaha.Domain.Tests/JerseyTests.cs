using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Tests;

/// <summary>Hazır avatar (Dilim 29): forma rengi ve numara.</summary>
public sealed class JerseyTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(99)]
    public void ANumberFrom1To99_IsWorn(int number)
    {
        var profile = Profile();

        profile.WearJersey(new Jersey(JerseyColor.Blue, number));

        Assert.Equal((JerseyColor.Blue, number), (profile.JerseyColor, profile.JerseyNumber));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(-7)]
    public void AnyOtherNumber_IsRefused(int number) =>
        Assert.Equal("profile.invalid_jersey_number", Assert.Throws<DomainException>(() => new Jersey(JerseyColor.Blue, number)).Code);

    [Fact]
    public void AnUnknownColor_IsRefused() =>
        Assert.Equal("profile.invalid_jersey_color", Assert.Throws<DomainException>(() => new Jersey((JerseyColor)11, 7)).Code);

    [Fact]
    public void TakingItOff_ClearsBoth()
    {
        var profile = Profile();
        profile.WearJersey(new Jersey(JerseyColor.Red, 10));

        profile.WearJersey(null);

        Assert.Null(profile.JerseyColor);
        Assert.Null(profile.JerseyNumber);
    }

    [Fact]
    public void ADeletedAccount_LosesIt_AndCannotWearANewOne()
    {
        var profile = Profile();
        profile.WearJersey(new Jersey(JerseyColor.Red, 10));

        profile.MarkDeleted(DateTimeOffset.UnixEpoch);

        Assert.Null(profile.JerseyColor);
        Assert.Null(profile.JerseyNumber);
        Assert.Equal("profile.deleted", Assert.Throws<DomainException>(() => profile.WearJersey(new Jersey(JerseyColor.Red, 10))).Code);
    }

    private static PlayerProfile Profile() => new(Guid.NewGuid(), Position.Forward, 34001);
}
