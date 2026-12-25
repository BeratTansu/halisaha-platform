using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Opponents;
using Halisaha.Application.Queries.Opponents;
using Halisaha.Application.Queries.Squads;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <inheritdoc cref="IOpponentQueries"/>
internal sealed class OpponentQueries(HalisahaDbContext context) : IOpponentQueries
{
    private const int MaxPastOpponents = 10;

    public async Task<IReadOnlyList<OpponentAdResult>> SearchAsync(
        int districtId, Guid viewerId, DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        var provinceId = await context.Districts.Where(d => d.Id == districtId).Select(d => d.ProvinceId).SingleOrDefaultAsync(cancellationToken);

        // Kaptanıyla aramda engel olan takım listede yok: nedenini söylemeden, arama gibi.
        var visible = context.Squads.Where(s => s.ClosedAt == null && !context.UserBlocks.Any(b =>
            (b.BlockerId == viewerId && s.Members.Any(m => m.Role == SquadRole.Captain && m.UserId == b.BlockedId))
            || (b.BlockedId == viewerId && s.Members.Any(m => m.Role == SquadRole.Captain && m.UserId == b.BlockerId))));

        var ads = await (from ad in context.SquadAds
                         join squad in visible on ad.SquadId equals squad.Id
                         join district in context.Districts on ad.DistrictId equals district.Id
                         where ad.ClosedAt == null && ad.ExpiresAt > now && district.ProvinceId == provinceId
                         orderby ad.DistrictId == districtId descending, ad.ExpiresAt, ad.Id
                         select new
                         {
                             Near = ad.DistrictId == districtId, When = ad.ExpiresAt, ad.Id, Squad = new SquadBadge(squad.Id, squad.Name, squad.Color),
                             District = district.Name, ad.Day, ad.Slot, ad.TeamSize, ad.Tempo, IsMine = squad.Members.Any(m => m.UserId == viewerId),
                         })
            .Take(limit).ToListAsync(cancellationToken);

        var matches = await (from match in context.Matches
                             join squad in visible on match.SquadId equals squad.Id
                             where match.SeeksOpponentSince != null && match.Status == MatchStatus.Open && match.StartsAt > now
                                   && match.Venue!.District!.ProvinceId == provinceId
                             orderby match.Venue!.DistrictId == districtId descending, match.StartsAt, match.Id
                             select new
                             {
                                 Near = match.Venue!.DistrictId == districtId, When = match.StartsAt, match.Id,
                                 Squad = new SquadBadge(squad.Id, squad.Name, squad.Color), District = match.Venue.District!.Name, VenueName = match.Venue.Name,
                                 match.Capacity, match.Tempo, match.PricePerPlayer, IsMine = squad.Members.Any(m => m.UserId == viewerId),
                             })
            .Take(limit).ToListAsync(cancellationToken);

        var records = await RecordsAsync([.. ads.Select(a => a.Squad.Id).Concat(matches.Select(m => m.Squad.Id))], cancellationToken);
        return
        [
            .. ads.Select(a => (a.Near, a.When, Row: new OpponentAdResult(
                    a.Id, null, a.Squad, a.District, a.Day, a.Slot, null, null, a.TeamSize, a.Tempo, null, records[a.Squad.Id], a.IsMine)))
                .Concat(matches.Select(m => (m.Near, m.When, Row: new OpponentAdResult(
                    null, m.Id, m.Squad, m.District, null, null, m.When, m.VenueName, MatchSizes.TeamSizeOf(Domain.Enums.MatchType.WithOpponent, m.Capacity),
                    m.Tempo, m.PricePerPlayer, records[m.Squad.Id], m.IsMine))))
                .OrderByDescending(x => x.Near).ThenBy(x => x.When)
                .Take(limit)
                .Select(x => x.Row),
        ];
    }

    public async Task<SquadBoardResult> GetBoardAsync(Guid squadId, Guid viewerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var squad = await context.Squads.Where(s => s.Id == squadId)
            .Select(s => new { Badge = new SquadBadge(s.Id, s.Name, s.Color), s.Tempo, s.OfferCode })
            .SingleAsync(cancellationToken);

        var ads = await context.SquadAds.Where(a => a.SquadId == squadId && a.ClosedAt == null && a.ExpiresAt > now)
            .OrderBy(a => a.ExpiresAt)
            .Select(a => new MySquadAdResult(a.Id, a.Day, a.Slot, a.TeamSize, a.Tempo, a.ExpiresAt))
            .ToListAsync(cancellationToken);

        var mine = context.Squads.Where(s => s.Id == squadId).SelectMany(s => s.Members);
        var offers = await (from offer in context.SquadOffers
                            join other in context.Squads on (offer.FromSquadId == squadId ? offer.ToSquadId : offer.FromSquadId) equals other.Id
                            join venue in context.Venues on offer.VenueId equals venue.Id
                            where (offer.FromSquadId == squadId || offer.ToSquadId == squadId) && other.ClosedAt == null
                                  && offer.Status == SquadOfferStatus.Pending && offer.ExpiresAt > now
                            orderby offer.StartsAt, offer.Id
                            select new
                            {
                                Incoming = offer.ToSquadId == squadId, offer.Id, Other = new SquadBadge(other.Id, other.Name, other.Color), offer.StartsAt,
                                offer.VenueId, VenueName = venue.Name, District = venue.District!.Name, offer.TeamSize, offer.PricePerPlayer, offer.Tempo,
                                offer.ExpiresAt, Common = other.Members.Count(m => mine.Any(x => x.UserId == m.UserId)), offer.MatchId, offer.SentById,
                            })
            .ToListAsync(cancellationToken);

        var played = await (from match in context.Matches
                            where match.SquadId == squadId && match.PairingId != null && match.StartsAt <= now
                            from opponent in context.Matches.Where(o => o.PairingId == match.PairingId && o.Id != match.Id)
                            join other in context.Squads on opponent.SquadId equals other.Id
                            orderby match.StartsAt descending
                            select new { Squad = new SquadBadge(other.Id, other.Name, other.Color), match.StartsAt, match.ScoreA, match.ScoreB, IsOpen = other.ClosedAt == null })
            .Take(MaxPastOpponents * 5).ToListAsync(cancellationToken);

        var records = await RecordsAsync([.. offers.Select(o => o.Other.Id)], cancellationToken);
        var rows = offers.Select(o => (o.Incoming, Row: new SquadOfferResult(
            o.Id, o.Other, records[o.Other.Id], o.StartsAt, o.VenueId, o.VenueName, o.District, o.TeamSize, o.PricePerPlayer, o.Tempo, o.ExpiresAt, o.Common,
            CanCounter: o.Incoming && o.MatchId is null, SentByMe: o.SentById == viewerId))).ToList();
        return new SquadBoardResult(
            squad.Badge, squad.Tempo, squad.OfferCode, ads, [.. rows.Where(r => r.Incoming).Select(r => r.Row)],
            [.. rows.Where(r => !r.Incoming).Select(r => r.Row)],
            [.. played.DistinctBy(p => p.Squad.Id).Take(MaxPastOpponents).Select(p => new PastOpponentResult(p.Squad, p.StartsAt, p.ScoreA, p.ScoreB, p.IsOpen))]);
    }

    public async Task<OfferTargetResult?> GetTargetAsync(Guid fromSquadId, OfferTarget target, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ad = target.AdId is null ? null : await context.SquadAds.AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == target.AdId && a.ClosedAt == null && a.ExpiresAt > now, cancellationToken);
        var match = target.MatchId is null ? null : await context.Matches
            .Where(m => m.Id == target.MatchId && m.SeeksOpponentSince != null && m.Status == MatchStatus.Open && m.StartsAt > now)
            .Select(m => new { m.SquadId, m.StartsAt, VenueName = m.Venue!.Name, m.Capacity, m.Tempo, m.PricePerPlayer })
            .SingleOrDefaultAsync(cancellationToken);
        var squadId = target.SquadId ?? ad?.SquadId ?? match?.SquadId;
        var mine = context.Squads.Where(s => s.Id == fromSquadId).SelectMany(s => s.Members);
        var squad = await (from s in context.Squads
                           join district in context.Districts on s.DistrictId equals district.Id
                           where s.ClosedAt == null && (target.Code != null ? s.OfferCode == target.Code : s.Id == squadId)
                           select new
                           {
                               Badge = new SquadBadge(s.Id, s.Name, s.Color), District = district.Name, district.ProvinceId, s.Tempo, Members = s.Members.Count(),
                               Common = s.Members.Count(m => mine.Any(x => x.UserId == m.UserId)),
                           }).SingleOrDefaultAsync(cancellationToken);
        if (squad is null)
        {
            return null;
        }

        return new OfferTargetResult(
            squad.Badge, squad.District, squad.ProvinceId, (await RecordsAsync([squad.Badge.Id], cancellationToken))[squad.Badge.Id], squad.Members, squad.Common,
            ad?.Day, ad?.Slot, match?.StartsAt, match?.VenueName,
            ad?.TeamSize ?? (match is null ? null : MatchSizes.TeamSizeOf(Domain.Enums.MatchType.WithOpponent, match.Capacity)),
            match is null ? ad?.Tempo ?? squad.Tempo : match.Tempo, match?.PricePerPlayer);
    }

    public Task<PairingRow?> GetPairingAsync(Guid matchId, Guid viewerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var phoneCutoff = now - RosterPhones.VisibleAfterStart;
        return (from match in context.Matches
                where match.Id == matchId && match.PairingId != null
                from opponent in context.Matches.Where(o => o.PairingId == match.PairingId && o.Id != match.Id)
                join us in context.Squads on match.SquadId equals us.Id
                join them in context.Squads on opponent.SquadId equals them.Id
                join organizer in context.Users on opponent.OrganizerUserId equals organizer.Id
                let pairing = match.Pairing!
                select new PairingRow(
                    opponent.Id, new SquadBadge(us.Id, us.Name, us.Color), new SquadBadge(them.Id, them.Name, them.Color), organizer.ShortName,
                    // Kadro telefonundaki koşullar (RosterPhones), yalnızca karşı maçın organizatörüne.
                    match.OrganizerUserId == viewerId && match.Status == MatchStatus.Open && match.StartsAt > phoneCutoff && organizer.ShowPhoneOnRoster
                        ? organizer.PhoneNumber
                        : null,
                    match.PairingSide!.Value, pairing.BookedBy, pairing.VenueBookedAt != null, match.OrganizerUserId == viewerId,
                    us.Members.Where(m => m.UserId == viewerId && us.ClosedAt == null).Select(m => (SquadRole?)m.Role).FirstOrDefault(),
                    pairing.ChangeBy, pairing.ChangeVenueId, context.Venues.Where(v => v.Id == pairing.ChangeVenueId).Select(v => v.Name).FirstOrDefault(),
                    pairing.ChangeStartsAt, pairing.ScoreBy, pairing.ScoreA, pairing.ScoreB, pairing.ScoreProposedAt, pairing.ScoreAgreedAt != null,
                    match.Status, match.StartsAt,
                    opponent.CompletedAt == null || match.CompletedAt < opponent.CompletedAt ? match.CompletedAt ?? opponent.CompletedAt : opponent.CompletedAt))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Karneler: oynanan maç bütün tamamlananlar, galibiyet yalnızca iki takımın uzlaştığı skorlardan.</summary>
    private async Task<IReadOnlyDictionary<Guid, SquadRecord>> RecordsAsync(IReadOnlyCollection<Guid> squadIds, CancellationToken cancellationToken) =>
        await RecordsOf(context, squadIds.Distinct().ToArray()).ToDictionaryAsync(x => x.Id, x => x.Record, cancellationToken);

    internal static IQueryable<SquadRecordRow> RecordsOf(HalisahaDbContext context, Guid[] squadIds) =>
        context.Squads.Where(s => squadIds.Contains(s.Id)).Select(s => new SquadRecordRow(s.Id, new SquadRecord(
            context.Matches.Count(m => m.SquadId == s.Id && m.Status == MatchStatus.Completed),
            context.Matches.Count(m => m.SquadId == s.Id && m.Pairing!.ScoreAgreedAt != null && m.ScoreA > m.ScoreB),
            context.Matches.Count(m => m.SquadId == s.Id && m.Pairing!.ScoreAgreedAt != null && m.ScoreA == m.ScoreB),
            context.Matches.Count(m => m.SquadId == s.Id && m.Pairing!.ScoreAgreedAt != null && m.ScoreA < m.ScoreB))));
}

internal sealed record SquadRecordRow(Guid Id, SquadRecord Record);
