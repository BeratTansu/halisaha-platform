using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="IOpponentRepository"/>
internal sealed class OpponentRepository(HalisahaDbContext context) : IOpponentRepository
{
    public async Task<IReadOnlyList<SquadAd>> ListOpenAdsAsync(Guid squadId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.SquadAds.Where(a => a.SquadId == squadId && a.ClosedAt == null && a.ExpiresAt > now).ToListAsync(cancellationToken);

    public Task<SquadAd?> GetAdAsync(Guid adId, CancellationToken cancellationToken) =>
        context.SquadAds.SingleOrDefaultAsync(a => a.Id == adId, cancellationToken);

    public Task<SquadOffer?> GetOfferAsync(Guid offerId, CancellationToken cancellationToken) =>
        context.SquadOffers.SingleOrDefaultAsync(o => o.Id == offerId, cancellationToken);

    public Task<OfferEnds?> GetOfferEndsAsync(Guid offerId, CancellationToken cancellationToken) =>
        context.SquadOffers.Where(o => o.Id == offerId)
            .Select(o => new OfferEnds(o.FromSquadId, o.ToSquadId, o.SentById, o.MatchId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<Guid?> GetSquadIdOfAdAsync(Guid adId, CancellationToken cancellationToken) =>
        context.SquadAds.Where(a => a.Id == adId).Select(a => (Guid?)a.SquadId).SingleOrDefaultAsync(cancellationToken);

    public Task<Guid?> GetSquadIdByCodeAsync(Guid code, CancellationToken cancellationToken) =>
        context.Squads.Where(s => s.OfferCode == code && s.ClosedAt == null).Select(s => (Guid?)s.Id).SingleOrDefaultAsync(cancellationToken);

    public Task<bool> HavePlayedAsync(Guid squadId, Guid otherSquadId, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.Matches.AnyAsync(
            m => m.SquadId == squadId && m.PairingId != null && m.StartsAt <= now && m.Pairing!.Matches.Any(o => o.SquadId == otherSquadId),
            cancellationToken);

    public async Task<OfferFacts> GetFactsAsync(Guid fromSquadId, Guid toSquadId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Süresi geçmiş ama hâlâ Pending duran satır yeni teklifin unique index'ine takılmasın.
        await context.SquadOffers
            .Where(o => o.FromSquadId == fromSquadId && o.Status == SquadOfferStatus.Pending && o.ExpiresAt <= now)
            .ExecuteUpdateAsync(set => set.SetProperty(o => o.Status, SquadOfferStatus.Closed), cancellationToken);

        var captains = await context.Squads.Where(s => s.Id == fromSquadId || s.Id == toSquadId).SelectMany(s => s.Members)
            .Where(m => m.Role == SquadRole.Captain).Select(m => m.UserId).ToListAsync(cancellationToken);
        return new OfferFacts(
            await context.SquadOffers.CountAsync(o => o.FromSquadId == fromSquadId && o.Status == SquadOfferStatus.Pending, cancellationToken),
            await context.SquadOffers.AnyAsync(
                o => o.Status == SquadOfferStatus.Pending && o.ExpiresAt > now
                    && ((o.FromSquadId == fromSquadId && o.ToSquadId == toSquadId) || (o.FromSquadId == toSquadId && o.ToSquadId == fromSquadId)),
                cancellationToken),
            await context.SquadOffers
                .Where(o => o.FromSquadId == fromSquadId && o.ToSquadId == toSquadId && o.Status == SquadOfferStatus.Rejected
                    && o.AdId == null && o.MatchId == null)
                .MaxAsync(o => o.RespondedAt, cancellationToken),
            await context.UserBlocks.AnyAsync(b => captains.Contains(b.BlockerId) && captains.Contains(b.BlockedId), cancellationToken));
    }

    public async Task<IReadOnlyList<SquadOffer>> ListConflictingAsync(SquadOffer accepted, TimeSpan gap, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        Guid[] squads = [accepted.FromSquadId, accepted.ToSquadId];
        var (after, before) = (accepted.StartsAt - gap, accepted.StartsAt + gap);
        return await context.SquadOffers
            .Where(o => o.Id != accepted.Id && o.Status == SquadOfferStatus.Pending
                && (squads.Contains(o.FromSquadId) || squads.Contains(o.ToSquadId))
                && ((o.StartsAt > after && o.StartsAt < before)
                    || (accepted.AdId != null && o.AdId == accepted.AdId)
                    || (accepted.MatchId != null && o.MatchId == accepted.MatchId)))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListSquadIdsOfGameAsync(Guid matchId, CancellationToken cancellationToken) =>
        await context.Matches
            .Where(m => m.SquadId != null
                && (m.Id == matchId || (m.PairingId != null && m.PairingId == context.Matches.Where(x => x.Id == matchId).Select(x => x.PairingId).FirstOrDefault())))
            .Select(m => m.SquadId!.Value)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListBookingReminderDueAsync(DateTimeOffset now, DateTimeOffset until, CancellationToken cancellationToken)
    {
        var before = MatchPairing.BookingReminderBefore;
        return await context.Matches
            .Where(m => m.Status == MatchStatus.Open && m.StartsAt > now && m.StartsAt <= until && m.PairingId != null
                && m.Pairing!.VenueBookedAt == null && m.Pairing.BookingReminderSentAt == null && m.Pairing.BookedBy == m.PairingSide
                && m.Pairing.CreatedAt <= m.StartsAt - before)
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListSilentScoresAsync(DateTimeOffset proposedBefore, CancellationToken cancellationToken) =>
        await context.Matches
            .Where(m => m.PairingId != null && m.PairingSide == Team.A
                && m.Pairing!.ScoreBy != null && m.Pairing.ScoreAgreedAt == null && m.Pairing.ScoreProposedAt <= proposedBefore)
            .OrderBy(m => m.Id)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);

    public async Task<int> DeleteObsoleteAsync(DateTimeOffset adsEndedBefore, DateTimeOffset offersSentBefore, CancellationToken cancellationToken) =>
        await context.SquadOffers.Where(o => o.CreatedAt < offersSentBefore).ExecuteDeleteAsync(cancellationToken)
        + await context.SquadAds.Where(a => a.ExpiresAt < adsEndedBefore || a.ClosedAt < adsEndedBefore).ExecuteDeleteAsync(cancellationToken)
        + await context.MatchPairings.Where(p => !p.Matches.Any()).ExecuteDeleteAsync(cancellationToken);

    public void Add(SquadAd ad) => context.SquadAds.Add(ad);

    public void Add(SquadOffer offer) => context.SquadOffers.Add(offer);

    public void Add(MatchPairing pairing) => context.MatchPairings.Add(pairing);
}
