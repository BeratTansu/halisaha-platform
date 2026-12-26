using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;

namespace Halisaha.Domain.Errors;

/// <summary>Rakip ilanı, teklif ve bağlı maç hataları (Karar 42). Teklifin iki takımından birinde olmayana teklif "yok"tur (404).</summary>
public static class OfferErrors
{
    public static DomainException NotFound() => DomainException.NotFound("squad_offer.not_found", "The offer was not found.");

    public static DomainException NotOpen() =>
        DomainException.Conflict("squad_offer.not_open", "This offer has already been answered, withdrawn or has expired.");

    public static DomainException TermsChanged() =>
        DomainException.Conflict("squad_offer.terms_changed", "Your match's time or venue has changed since this offer was sent.");

    public static DomainException SamePerson() =>
        DomainException.Conflict("squad_offer.same_person", "The manager who sent the offer cannot also accept it; another manager must.");

    public static DomainException SameSquad() => DomainException.Validation("squad_offer.same_squad", "A team cannot play against itself.");

    public static DomainException TooLate() => DomainException.Conflict("squad_offer.too_late", "The match starts too soon for a new offer.");

    public static DomainException Unavailable() =>
        DomainException.Conflict("squad_offer.unavailable", "An offer cannot be sent to this team right now.");

    public static DomainException AlreadyPending() =>
        DomainException.Conflict("squad_offer.already_pending", "There is already an open offer between these teams.");

    public static DomainException TooManyPending() =>
        DomainException.Conflict("squad_offer.too_many_pending", $"A team can have at most {SquadOffer.MaxPendingPerSquad} open offers.");

    public static DomainException CannotCounter() =>
        DomainException.Conflict("squad_offer.cannot_counter", "The time is your own match's; edit the match instead.");

    public static DomainException NotReachable() =>
        DomainException.Forbidden("squad_offer.not_reachable", "Use the team's ad, its offer link, or a team you have played before.");

    public static DomainException LinkInvalid() => DomainException.NotFound("squad_offer.link_invalid", "This offer link is no longer valid.");

    public static DomainException AdNotFound() => DomainException.NotFound("squad_ad.not_found", "The ad was not found.");

    public static DomainException AdClosed() => DomainException.Conflict("squad_ad.closed", "This team is no longer looking for an opponent.");

    public static DomainException AdExists() => DomainException.Conflict("squad_ad.exists", "The team already has an ad for that time.");

    public static DomainException TooManyAds() =>
        DomainException.Conflict("squad_ad.too_many", $"A team can have at most {SquadAd.MaxOpenPerSquad} open ads.");

    public static DomainException CannotSeek() =>
        DomainException.Conflict("match.cannot_seek_opponent", "Only a team's own match against an opponent can look for one.");

    public static DomainException NotPaired() => DomainException.Conflict("match.not_paired", "This match has no opponent on the platform.");

    public static DomainException OnOtherSide() =>
        DomainException.Conflict("match.on_other_side", "The player is on the other team's roster for this match.");

    public static DomainException NeedsAgreement() => DomainException.Conflict(
        "match.change_needs_agreement", "The time, venue and team size of this match are shared with the opponent; propose the change instead.");

    public static DomainException NotBooker() =>
        DomainException.Forbidden("match.not_venue_booker", "Only the team that books the venue can confirm it.");

    public static DomainException NothingChanged() => DomainException.Validation("match_change.nothing_changed", "The time and venue are the same.");

    public static DomainException ChangePending() =>
        DomainException.Conflict("match_change.pending", "The opponent has already proposed a change; answer it first.");

    public static DomainException NoChange() => DomainException.Conflict("match_change.none", "There is no proposed change to answer.");

    public static DomainException ScoreAgreed() => DomainException.Conflict("score.already_agreed", "Both teams have agreed on the score.");

    public static DomainException NoScore() => DomainException.Conflict("score.none_pending", "There is no score waiting for your answer.");
}
