using Halisaha.Application.Queries.Notifications;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Authentication.RefreshTokens;
using Halisaha.Web.Legal;

namespace Halisaha.Api.Tests.Web;

/// <summary>
/// Aydınlatma metnindeki süreler sunucudaki kuralların aynısı (Dilim 28). Web o projelere referans vermediği için sayılar iki yerde;
/// biri değişip diğeri kalırsa kullanıcıya yanlış süre söylenmiş olurdu.
/// </summary>
public class LegalTextTests
{
    [Fact]
    public void TheDurationsInTheNotice_AreTheOnesTheServerApplies()
    {
        Assert.Equal(LegalText.SessionDays, new RefreshTokenOptions().SessionLifetimeDays);
        Assert.Equal(NotificationLimits.RetentionDays, LegalText.NotificationDays);
        Assert.Equal(ReportPolicy.Retention, TimeSpan.FromDays(LegalText.ReportDays));
        Assert.Equal(SuspensionPolicy.RetentionAfterLift, TimeSpan.FromDays(LegalText.SuspensionDaysAfterLift));
        Assert.Equal(AvailabilityWindow.RepeatDuration, TimeSpan.FromDays(7 * LegalText.AvailabilityWeeks));
        Assert.Equal(FriendshipPolicy.Cooldown, TimeSpan.FromDays(LegalText.FriendRequestDays));
        Assert.Equal(LegalText.MinimumRatings, FriendshipPolicy.MinRatingsForVisibleLevel);
        Assert.Equal(ChatPolicy.MatchRetention, TimeSpan.FromDays(LegalText.MatchChatDays));
        Assert.Equal(ChatPolicy.DirectRetention, TimeSpan.FromDays(LegalText.DirectMessageDays));
        Assert.Equal(Halisaha.Domain.Entities.VenueSuggestion.Retention, TimeSpan.FromDays(LegalText.VenueSuggestionDays));
        Assert.Equal(Halisaha.Domain.Entities.AdminAction.Retention, TimeSpan.FromDays(LegalText.AdminActionDays));
        Assert.Equal(Halisaha.Domain.Entities.SquadInvitation.Lifetime, TimeSpan.FromDays(LegalText.SquadInvitationDays));
        Assert.Equal(Halisaha.Domain.Entities.SquadAnswer.Retention, TimeSpan.FromDays(LegalText.SquadAnswerDays));
        Assert.Equal(Halisaha.Domain.Entities.SquadApplication.Lifetime, TimeSpan.FromDays(LegalText.SquadApplicationDays));
        Assert.Equal(Halisaha.Domain.Entities.SquadApplication.WaitAfterRejection, TimeSpan.FromDays(LegalText.SquadApplicationRejectedDays));
        Assert.Equal(Halisaha.Domain.Entities.SquadApplication.AfterMatch, TimeSpan.FromDays(LegalText.AfterSquadMatchDays));
        Assert.Equal(Halisaha.Domain.Entities.SquadOffer.Retention, TimeSpan.FromDays(LegalText.OpponentDays));
        Assert.Equal(Halisaha.Domain.Entities.SquadAd.Retention, TimeSpan.FromDays(LegalText.OpponentDays));
        Assert.Equal(ChatPolicy.MaxLength, Halisaha.Web.Matches.ChatText.MaxLength);
        Assert.Equal(RosterPhones.VisibleAfterStart, TimeSpan.FromHours(LegalText.PhoneHoursAfterStart));
    }
}
