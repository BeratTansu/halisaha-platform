using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Availability;
using Halisaha.Application.Errors;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Commands.Opponents;

public sealed record PostSquadAdCommand(Guid ActorId, Guid SquadId, DateOnly? Day, AvailabilitySlots? Slot, int? TeamSize, Tempo? Tempo);

/// <summary>"Rakip arıyoruz, sahamız yok" (Karar 42-4). 400 gün, parça, kaça kaç; 403/404 takım; 409 <c>squad_ad.exists</c>, <c>squad_ad.too_many</c>.</summary>
public sealed class PostSquadAdHandler(Squads.SquadSteps steps, IOpponentRepository opponents)
{
    public async Task<Guid> HandleAsync(PostSquadAdCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command is not { Day: { } day, Slot: { } slot, TeamSize: { } teamSize })
        {
            throw DomainException.Validation("squad_ad.incomplete", "Choose the day, the part of the day and the team size.");
        }

        var id = Guid.Empty;
        await steps.RunAsync(command.ActorId, command.SquadId, [], null, async (squad, now, ct) =>
        {
            var ad = SquadAd.Post(
                squad, command.ActorId, day, slot, teamSize, command.Tempo, await opponents.ListOpenAdsAsync(squad.Id, now, ct), AvailabilityClock.Zone, now);
            opponents.Add(ad);
            id = ad.Id;
        }, cancellationToken);
        return id;
    }
}

public sealed record CloseSquadAdCommand(Guid ActorId, Guid SquadId, Guid AdId);

public sealed class CloseSquadAdHandler(Squads.SquadSteps steps, IOpponentRepository opponents)
{
    public Task HandleAsync(CloseSquadAdCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunAsync(command.ActorId, command.SquadId, [], null, async (squad, now, ct) =>
        {
            squad.EnsureManager(command.ActorId);
            var ad = await opponents.GetAdAsync(command.AdId, ct);
            if (ad?.SquadId != squad.Id)
            {
                throw OfferErrors.AdNotFound();
            }

            ad.Close(now);
        }, cancellationToken);
    }
}

public sealed record RenewOfferCodeCommand(Guid ActorId, Guid SquadId, bool Open);

/// <summary>"Bize maç teklif et" bağlantısını açar, yeniler ya da kapatır.</summary>
public sealed class RenewOfferCodeHandler(Squads.SquadSteps steps)
{
    public async Task<Guid?> HandleAsync(RenewOfferCodeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        Guid? code = null;
        await steps.RunAsync(command.ActorId, command.SquadId, [], null, (squad, _, _) =>
        {
            code = squad.RenewOfferCode(command.ActorId, command.Open);
            return Task.CompletedTask;
        }, cancellationToken);
        return code;
    }
}

/// <summary>Teklifin kime gittiği; tam biri dolu.</summary>
public sealed record OfferTarget(Guid? AdId = null, Guid? MatchId = null, Guid? Code = null, Guid? SquadId = null)
{
    internal void EnsureOne()
    {
        if (new[] { AdId, MatchId, Code, SquadId }.Count(id => id is not null) != 1)
        {
            throw DomainException.Validation("squad_offer.invalid_target", "Give exactly one of adId, matchId, code and squadId.");
        }
    }
}

/// <summary>Teklifin maçı. Rakip arayan maça giderken yalnızca ücret okunur, gerisi o maçındır.</summary>
public sealed record OfferInput(int? VenueId, DateTimeOffset? StartsAt, int? TeamSize, int? PricePerPlayer, Tempo? Tempo)
{
    internal OfferTerms ToTerms() => this is { VenueId: { } venueId, StartsAt: { } startsAt, TeamSize: { } teamSize }
        ? new OfferTerms(venueId, startsAt, teamSize, PricePerPlayer, Tempo)
        : throw DomainException.Validation("squad_offer.incomplete", "An offer needs a venue, a time and a team size.");
}

public sealed record SendOfferCommand(Guid ActorId, Guid SquadId, OfferTarget Target, OfferInput Terms);

/// <summary>
/// Teklif gönderir. 400 eksik ya da geçersiz şart; 403 <c>squad.not_manager</c>, <c>squad_offer.not_reachable</c> (ne ilan, ne bağlantı, ne
/// eski rakip); 404 takım, ilan ya da bağlantı yok; 409 <c>squad_ad.closed</c>, <c>squad_offer.unavailable</c>, <c>.already_pending</c>,
/// <c>.too_many_pending</c>, <c>.too_late</c>, <c>squad.match_too_close</c>, <c>match.venue_inactive</c>, <c>profile.position_required</c>.
/// </summary>
public sealed class SendOfferHandler(OfferSteps steps, IOpponentRepository opponents, ISquadRepository squads, TimeProvider timeProvider)
{
    public async Task<Guid> HandleAsync(SendOfferCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Target.EnsureOne();
        await steps.EnsureCanOrganizeAsync(command.ActorId, cancellationToken);
        var toSquadId = await ResolveAsync(command, cancellationToken);
        var terms = command.Target.MatchId is null ? command.Terms.ToTerms() : null;
        if (terms is not null)
        {
            await steps.EnsureVenueAsync(terms.VenueId, cancellationToken);
        }

        var id = Guid.Empty;
        await steps.RunAsync([command.ActorId], command.SquadId, toSquadId, command.Target.MatchId, async (game, ct) =>
        {
            var facts = await opponents.GetFactsAsync(game.From.Id, game.To.Id, game.Now, ct);
            SquadOffer offer;
            if (command.Target.MatchId is not null)
            {
                offer = SquadOffer.SendToMatch(
                    game.From, game.To, command.ActorId, game.Match ?? throw OfferErrors.AdClosed(), command.Terms.PricePerPlayer, facts, game.Now);
            }
            else if (command.Target.AdId is { } adId)
            {
                var ad = await opponents.GetAdAsync(adId, ct) ?? throw OfferErrors.AdNotFound();
                offer = SquadOffer.SendToAd(game.From, game.To, command.ActorId, ad, terms!, facts, game.Now);
            }
            else
            {
                offer = SquadOffer.SendDirect(game.From, game.To, command.ActorId, terms!, facts, game.Now);
            }

            await steps.EnsureFreeAsync(game.From.Id, offer.StartsAt, exceptMatchId: null, ct);
            opponents.Add(offer);
            id = offer.Id;
        }, cancellationToken);
        return id;
    }

    // İlanın, maçın ve kodun takımı sonradan değişmez; hâlâ açık mı sorusu kilitten sonra domain'de.
    private async Task<Guid> ResolveAsync(SendOfferCommand command, CancellationToken cancellationToken)
    {
        switch (command.Target)
        {
            case { AdId: { } adId }:
                return await opponents.GetSquadIdOfAdAsync(adId, cancellationToken) ?? throw OfferErrors.AdNotFound();
            case { MatchId: { } matchId }:
                return await squads.GetSquadIdOfMatchAsync(matchId, cancellationToken) ?? throw OfferErrors.AdClosed();
            case { Code: { } code }:
                return await opponents.GetSquadIdByCodeAsync(code, cancellationToken) ?? throw OfferErrors.LinkInvalid();
            default:
                var squadId = command.Target.SquadId!.Value;
                return await opponents.HavePlayedAsync(command.SquadId, squadId, timeProvider.GetUtcNow(), cancellationToken)
                    ? squadId
                    : throw OfferErrors.NotReachable();
        }
    }
}

public sealed record RejectOfferCommand(Guid ActorId, Guid OfferId);

public sealed class RejectOfferHandler(OfferSteps steps)
{
    public Task HandleAsync(RejectOfferCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunOnOfferAsync(command.ActorId, command.OfferId, withMatch: false, (game, offer, _) =>
        {
            offer.Reject(game.From, game.To, command.ActorId, game.Now);
            return Task.CompletedTask;
        }, cancellationToken);
    }
}

public sealed record WithdrawOfferCommand(Guid ActorId, Guid OfferId);

public sealed class WithdrawOfferHandler(OfferSteps steps)
{
    public Task HandleAsync(WithdrawOfferCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunOnOfferAsync(command.ActorId, command.OfferId, withMatch: false, (game, offer, _) =>
        {
            offer.Withdraw(game.From, command.ActorId, game.Now);
            return Task.CompletedTask;
        }, cancellationToken);
    }
}

public sealed record CounterOfferCommand(Guid ActorId, Guid OfferId, OfferInput Terms);

/// <summary>"Başka saat öner": gelen teklif kapanır, ters yönde yenisi gider. Dönen: yeni teklifin Id'si.</summary>
public sealed class CounterOfferHandler(OfferSteps steps, IOpponentRepository opponents)
{
    public async Task<Guid> HandleAsync(CounterOfferCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var terms = command.Terms.ToTerms();
        await steps.EnsureCanOrganizeAsync(command.ActorId, cancellationToken);
        await steps.EnsureVenueAsync(terms.VenueId, cancellationToken);
        var id = Guid.Empty;
        await steps.RunOnOfferAsync(command.ActorId, command.OfferId, withMatch: false, async (game, offer, ct) =>
        {
            var counter = offer.Counter(
                game.From, game.To, command.ActorId, terms, await opponents.GetFactsAsync(game.To.Id, game.From.Id, game.Now, ct), game.Now);
            await steps.EnsureFreeAsync(game.To.Id, counter.StartsAt, exceptMatchId: null, ct);
            opponents.Add(counter);
            id = counter.Id;
        }, cancellationToken);
        return id;
    }
}

public sealed record AcceptOfferCommand(Guid ActorId, Guid OfferId);

/// <summary>
/// Teklifi kabul eder: her takımın kendi rakipli maçı açılır (rakip arayan maç varsa o kullanılır), ikisi bağlanır, iki takımın bütün
/// üyelerine "var mısın?" sorulur, çakışan teklifler kapanır. İlk kabul geçerli: iki takım da kilitli. Dönen: kabul edenin maçı.
/// 403/404 yetki; 409 <c>squad_offer.not_open</c>, <c>.same_person</c>, <c>.terms_changed</c>, <c>squad.match_too_close</c>, <c>match.on_other_side</c>,
/// <c>match.venue_inactive</c>, <c>profile.position_required</c>.
/// </summary>
public sealed class AcceptOfferHandler(
    OfferSteps steps, IOpponentRepository opponents, ISquadRepository squads, IMatchRepository matches)
{
    public async Task<Guid> HandleAsync(AcceptOfferCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await steps.EnsureCanOrganizeAsync(command.ActorId, cancellationToken);
        var id = Guid.Empty;
        await steps.RunOnOfferAsync(command.ActorId, command.OfferId, withMatch: true, async (game, offer, ct) =>
        {
            offer.Accept(game.From, game.To, command.ActorId, game.Now);
            await steps.EnsureVenueAsync(offer.VenueId, ct);
            await steps.EnsureFreeAsync(game.From.Id, offer.StartsAt, exceptMatchId: null, ct);
            await steps.EnsureFreeAsync(game.To.Id, offer.StartsAt, offer.MatchId, ct);

            var senders = await squads.ListActiveMembersAsync(game.From.Id, ct);
            var receivers = await squads.ListActiveMembersAsync(game.To.Id, ct);
            var theirs = Open(OrganizerOf(offer, game.From, senders, command.ActorId), offer, game.From, senders, game.Now);
            matches.Add(theirs);
            Match mine;
            if (offer.MatchId is not null)
            {
                mine = game.Match ?? throw OfferErrors.NotOpen();
                if (mine.StartsAt != offer.StartsAt || mine.VenueId != offer.VenueId || mine.TeamSize != offer.TeamSize)
                {
                    throw OfferErrors.TermsChanged();
                }
            }
            else
            {
                mine = Open(command.ActorId, offer, game.To, receivers, game.Now);
                matches.Add(mine);
            }

            var venueIsOurs = offer.MatchId is not null;
            opponents.Add(MatchPairing.Join(
                theirs, mine, venueIsOurs ? Team.B : Team.A, venueIsOurs, command.ActorId, [.. game.From.Managers.Where(senders.Contains)], game.Now));

            if (offer.AdId is { } adId)
            {
                (await opponents.GetAdAsync(adId, ct))?.Close(game.Now);
            }

            foreach (var other in await opponents.ListConflictingAsync(offer, SquadRosters.MinGap, ct))
            {
                var ours = other.FromSquadId == game.From.Id || other.FromSquadId == game.To.Id;
                other.CloseAsTaken(ours ? null : await squads.GetAsync(other.FromSquadId, ct), game.Now);
            }

            id = mine.Id;
        }, cancellationToken);
        return id;
    }

    private static Match Open(Guid organizerId, SquadOffer offer, Squad squad, IReadOnlySet<Guid> active, DateTimeOffset now)
    {
        var match = Match.Create(
            organizerId, offer.VenueId, MatchType.WithOpponent, offer.StartsAt, MatchSizes.CapacityOf(MatchType.WithOpponent, offer.TeamSize),
            externalPlayerCount: 0, description: null, now, offer.PricePerPlayer, offer.Tempo);
        SquadRosters.Open(match, squad, active, now);
        return match;
    }

    /// <summary>Gönderen hâlâ yöneticiyse o; değilse takımın sıradaki etkin yöneticisi, kabul eden kişi olmamak şartıyla.</summary>
    private static Guid OrganizerOf(SquadOffer offer, Squad from, IReadOnlySet<Guid> active, Guid acceptedBy)
    {
        var managers = from.Managers.Where(id => active.Contains(id) && id != acceptedBy).ToList();
        return managers.Contains(offer.SentById) ? offer.SentById
            : managers.Count > 0 ? managers[0]
            : throw OfferErrors.SamePerson();
    }
}

/// <summary>Kilitli iki takım ve (varsa) bağlanacak maç.</summary>
public sealed record OfferGame(Squad From, Squad To, Match? Match, DateTimeOffset Now);

/// <summary>Teklif komutlarının iskeleti: profil(ler) → iki takım → maç kilitlenir, ancak ondan sonra yüklenir (AGENTS.md'deki sıra).</summary>
public sealed class OfferSteps(
    IFriendRepository friends, ISquadRepository squads, IMatchRepository matches, IOpponentRepository opponents, IUserQueries users,
    IVenueQueries venues, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task RunAsync(
        IReadOnlyCollection<Guid> playerIds, Guid fromSquadId, Guid toSquadId, Guid? matchId,
        Func<OfferGame, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (!(await friends.LockPlayersAsync([.. playerIds], ct)).Contains(playerIds.First()))
            {
                throw ProfileErrors.Required();
            }

            await squads.LockAsync([fromSquadId, toSquadId], ct);
            var match = matchId is { } id ? await matches.GetForUpdateAsync(id, ct) : null;
            var from = await squads.GetAsync(fromSquadId, ct) ?? throw SquadErrors.NotFound();
            var to = await squads.GetAsync(toSquadId, ct) ?? throw SquadErrors.NotFound();
            await change(new OfferGame(from, to, match, timeProvider.GetUtcNow()), ct);
        }, cancellationToken);

    public async Task RunOnOfferAsync(
        Guid actorId, Guid offerId, bool withMatch, Func<OfferGame, SquadOffer, CancellationToken, Task> change, CancellationToken cancellationToken)
    {
        var ends = await opponents.GetOfferEndsAsync(offerId, cancellationToken) ?? throw OfferErrors.NotFound();
        Guid[] players = withMatch && ends.SentById != actorId ? [actorId, ends.SentById] : [actorId];
        await RunAsync(players, ends.FromSquadId, ends.ToSquadId, withMatch ? ends.MatchId : null, async (game, ct) =>
            await change(game, await opponents.GetOfferAsync(offerId, ct) ?? throw OfferErrors.NotFound(), ct), cancellationToken);
    }

    /// <summary>Teklifi gönderen de kabul eden de kendi takımının maçını yürütür ve kadrosuna girer: maç açarken sorulanlar burada da.</summary>
    public async Task EnsureCanOrganizeAsync(Guid actorId, CancellationToken cancellationToken)
    {
        if (!await users.HasPlayerProfileAsync(actorId, cancellationToken))
        {
            throw ProfileErrors.Required();
        }

        if (await users.NeedsPositionAsync(actorId, cancellationToken))
        {
            throw ProfileErrors.PositionRequired();
        }
    }

    public async Task EnsureVenueAsync(int venueId, CancellationToken cancellationToken)
    {
        var venue = await venues.GetAsync(venueId, cancellationToken) ?? throw MatchCreationErrors.VenueNotFound();
        if (!venue.IsActive)
        {
            throw MatchCreationErrors.VenueInactive();
        }
    }

    public async Task EnsureFreeAsync(Guid squadId, DateTimeOffset startsAt, Guid? exceptMatchId, CancellationToken cancellationToken)
    {
        if (await squads.HasMatchNearAsync(squadId, startsAt, SquadRosters.MinGap, exceptMatchId, cancellationToken))
        {
            throw SquadErrors.MatchTooClose();
        }
    }
}
