using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using static Halisaha.Domain.Tests.TestData;

namespace Halisaha.Domain.Tests;

/// <summary>Maçı düzenleme (Dilim 38): kim, ne zaman, ne değişir, kim haber alır.</summary>
public sealed class EditMatchTests
{
    private static readonly DateTimeOffset NewStart = StartsAt.AddHours(3);

    private static Match MatchWithMert()
    {
        var match = OpenMatch();
        match.AddParticipant(Mert, Now);
        match.TakeNotifications();
        return match;
    }

    private static void Edit(
        Match match, Guid? actor = null, int venueId = 1, DateTimeOffset? startsAt = null, string? description = "Kramponsuz gelmeyin.",
        int? price = null, IReadOnlyCollection<Guid>? pending = null, DateTimeOffset? now = null) =>
        match.Edit(actor ?? Organizer, venueId, startsAt ?? StartsAt, description, price, pending ?? [], now ?? Now);

    private static void Refused(Action act, DomainErrorKind kind, string code)
    {
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal((kind, code), (exception.Kind, exception.Code));
    }

    [Fact]
    public void EverythingEditableChanges_TheRosterStays_AndThoseWhoSaidYesOrAreWaitingHear()
    {
        var match = MatchWithMert();

        Edit(match, venueId: 9, startsAt: NewStart, description: "  Üst saha  ", price: 250, pending: [Emre]);

        Assert.Equal((9, NewStart, "Üst saha", 250), (match.VenueId, match.StartsAt, match.Description, match.PricePerPlayer));
        Assert.True(match.IsParticipant(Mert));
        var news = match.TakeNotifications();
        Assert.All(news, n => Assert.Equal((NotificationType.MatchChanged, (Guid?)Organizer), (n.Type, n.ActorUserId)));
        Assert.Equal(new[] { Mert, Emre }.Order(), news.Select(n => n.RecipientUserId).Order()); // organizatör kendi değişikliğini duymaz
    }

    [Fact]
    public void OnlyTheDescription_IsSilent_AndNothingChanged_IsSilentToo()
    {
        var match = MatchWithMert();

        Edit(match, description: null);
        Edit(match, description: null);

        Assert.Null(match.Description);
        Assert.Empty(match.TakeNotifications());
    }

    [Fact]
    public void SomeoneElse_Is403_StartedOrCancelled_Is409_AndNothingChanges()
    {
        var match = MatchWithMert();
        Refused(() => Edit(match, actor: Mert, venueId: 9), DomainErrorKind.Forbidden, "match.not_organizer");
        Refused(() => Edit(match, venueId: 9, now: StartsAt), DomainErrorKind.Conflict, "match.started");
        match.Cancel(Organizer, Now);
        Refused(() => Edit(match, venueId: 9), DomainErrorKind.Conflict, "match.not_open");

        Assert.Equal(1, match.VenueId);
    }

    [Fact]
    public void ANewTimeInThePast_OrTooFar_IsRefused_LikeWhenCreating()
    {
        var match = MatchWithMert();

        Refused(() => Edit(match, startsAt: Now), DomainErrorKind.Validation, "match.start_in_past");
        Refused(() => Edit(match, startsAt: Now.AddYears(1)), DomainErrorKind.Validation, "match.start_too_far");
        Refused(() => Edit(match, price: -1), DomainErrorKind.Validation, "match.invalid_price");

        Assert.Equal(StartsAt, match.StartsAt);
        Assert.Empty(match.TakeNotifications());
    }
}
