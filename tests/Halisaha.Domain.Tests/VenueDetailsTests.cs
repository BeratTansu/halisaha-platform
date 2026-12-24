using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 36: sahanın telefonu ve özellikleri, oyuncunun saha önerisi.</summary>
public class VenueDetailsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("0216 555 12 34", "02165551234")]
    [InlineData("(0216) 555-12-34", "02165551234")]
    [InlineData("+90 216 555 12 34", "02165551234")]
    [InlineData("0090 532 111 22 33", "05321112233")]
    [InlineData("532 111 22 33", "05321112233")]
    [InlineData("0850 222 33 44", "08502223344")]
    [InlineData("444 12 34", "4441234")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void Phone_IsStoredInOneForm(string? typed, string? stored) => Assert.Equal(stored, VenuePhones.Normalize(typed));

    [Theory]
    [InlineData("12345")]
    [InlineData("0116 555 12 34")] // 1 ile başlayan alan kodu yok
    [InlineData("+49 30 123456")]
    [InlineData("0216 555 12 34 Ali Bey")] // kişi adı numaraya karışmasın
    public void Phone_ThatIsNotATurkishNumber_Is400(string typed) =>
        Assert.Equal("venue.invalid_phone", Assert.Throws<DomainException>(() => VenuePhones.Normalize(typed)).Code);

    [Fact]
    public void Amenities_AreReplacedAsAWhole_AndABadOneChangesNothing()
    {
        var venue = new Venue("Arena", "Moda Cd. 1", 40.98, 29.03, 34001);
        venue.SetAmenities("0216 555 12 34", VenueCover.Both, [8, 6, 8], true, false);
        Assert.Equal([6, 8], venue.TeamSizes);

        Assert.Equal("venue.invalid_team_size",
            Assert.Throws<DomainException>(() => venue.SetAmenities(null, null, [12], null, null)).Code);
        Assert.Equal("venue.invalid_cover",
            Assert.Throws<DomainException>(() => venue.SetAmenities(null, (VenueCover)9, [], null, null)).Code);
        Assert.Throws<DomainException>(() => venue.SetAmenities("abc", null, [], null, null));
        Assert.Equal(("02165551234", VenueCover.Both, true, false), (venue.Phone, venue.Cover, venue.HasShower, venue.HasParking));

        venue.SetAmenities(null, null, [], null, null);
        Assert.Equal((null, null, null, null), (venue.Phone, venue.Cover, venue.HasShower, venue.HasParking));
        Assert.Empty(venue.TeamSizes);
    }

    [Fact]
    public void Suggestion_IsDecidedOnce_AndOnlyApprovalTellsThePlayer()
    {
        var player = Guid.NewGuid();
        var venue = new Venue("Arena", "Moda Cd. 1", 40.98, 29.03, 34001);
        var approved = new VenueSuggestion(player, " Arena ", 34001, "  ", Now);
        var declined = new VenueSuggestion(player, "Şaka", 34001, "yok öyle bir yer", Now);
        Assert.Equal(("Arena", null), (approved.Name, approved.Note));

        approved.Approve(venue, Now);
        declined.Decline(VenueSuggestionStatus.AlreadyListed, Now);

        Assert.Equal(NotificationType.VenueSuggestionApproved, Assert.Single(approved.TakeNotifications()).Type);
        Assert.Empty(approved.TakeNotifications());
        Assert.Empty(declined.TakeNotifications());
        Assert.Equal("venue_suggestion.already_decided",
            Assert.Throws<DomainException>(() => approved.Decline(VenueSuggestionStatus.NotVerified, Now)).Code);
        Assert.Equal("venue_suggestion.already_decided", Assert.Throws<DomainException>(() => declined.Approve(venue, Now)).Code);
    }

    [Theory]
    [InlineData(VenueSuggestionStatus.Pending)]
    [InlineData(VenueSuggestionStatus.Approved)] // onay yalnızca sahayı eklemekle olur
    public void Suggestion_CannotBeDeclinedWithAnotherStatus(VenueSuggestionStatus reason)
    {
        var suggestion = new VenueSuggestion(Guid.NewGuid(), "Arena", 34001, null, Now);

        Assert.Equal("venue_suggestion.invalid_reason", Assert.Throws<DomainException>(() => suggestion.Decline(reason, Now)).Code);
        Assert.Equal(VenueSuggestionStatus.Pending, suggestion.Status);
    }
}
