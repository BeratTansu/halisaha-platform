using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>Öneri sorguları (Dilim 20). Projeksiyon; iç içe listeler de aynı SQL komutunda gelir.</summary>
internal sealed class SuggestionQueries(HalisahaDbContext context) : ISuggestionQueries
{
    public async Task<IReadOnlyList<SuggestionPlayerRow>> GetPlayersAsync(
        IReadOnlyCollection<Guid> playerIds, int recentMatches, CancellationToken cancellationToken)
    {
        var ids = playerIds.Distinct().ToList();
        var participations = context.Set<MatchParticipation>();

        var rows = await context.ActivePlayerProfiles
            .Where(p => ids.Contains(p.UserId))
            .OrderBy(p => p.UserId)
            .Select(p => new
            {
                p.UserId,
                p.PreferredDistrictId,
                p.PreferredDistrict!.ProvinceId,
                p.PreferredPosition,
                p.SkillLevel,
                // Saat alışkanlığı: "geldi" olduğu tamamlanmış maçlar, en yeniden (birlikte oynadıklarım ile aynı tanım).
                Recent = (from mine in participations
                          join match in context.Matches on mine.MatchId equals match.Id
                          where mine.PlayerId == p.UserId
                                && mine.Attendance == Attendance.Present
                                && match.Status == MatchStatus.Completed
                          orderby match.StartsAt descending
                          select match.StartsAt).Take(recentMatches).ToList(),
                // Dilim 27 (D9): oynadığı hat, oynanan kadro fotoğrafından (Dilim 22), en yeniden; fotoğrafı olmayan maç sayılmaz.
                Lines = (from mine in participations
                         join match in context.Matches on mine.MatchId equals match.Id
                         where mine.PlayerId == p.UserId
                               && mine.Attendance == Attendance.Present
                               && match.Status == MatchStatus.Completed
                               && mine.PlayedLine != null
                         orderby match.StartsAt descending, match.Id
                         select mine.PlayedLine!.Value).Take(Domain.Rules.MatchFit.LineHistoryMatches).ToList(),
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(r => new SuggestionPlayerRow(
            r.UserId, r.PreferredDistrictId, r.ProvinceId, r.PreferredPosition, r.SkillLevel, r.Recent, r.Lines))];
    }

    public async Task<IReadOnlyList<SuggestionMatchRow>> ListCandidatesAsync(
        Guid playerId, int provinceId, DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        // Katılınabilir: aramadaki tanımın aynısı (MatchQueries.SearchAsync). İlişki yok: organizatör değil, kadroda değil, bu
        // maçta herhangi bir isteği yok. Geri çektiği ya da reddedildiği maçı yeniden önermeyiz: o maçı zaten biliyor.
        var heldAfter = now + Domain.Rules.WeeklyMatches.SpotsHeldUntil;
        var matches = context.Matches
            .Where(m => m.Status == MatchStatus.Open
                        && m.IsListed
                        && m.StartsAt > now
                        && m.Capacity > m.Guests.Count() + m.Participations.Count()
                            + (m.StartsAt > heldAfter
                                ? context.MatchRequests.Count(r => r.MatchId == m.Id && r.Source == RequestSource.Weekly && r.Status == RequestStatus.Pending)
                                : 0)
                        && m.Venue!.IsActive
                        && m.Venue.District!.ProvinceId == provinceId
                        && m.OrganizerUserId != playerId
                        && !m.Participations.Any(p => p.PlayerId == playerId)
                        && !context.MatchRequests.Any(r => r.MatchId == m.Id && r.PlayerId == playerId))
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Take(take);

        return await ProjectAsync(matches, cancellationToken, heldAfter);
    }

    public async Task<SuggestionMatchRow?> GetMatchAsync(Guid matchId, CancellationToken cancellationToken) =>
        (await ProjectAsync(context.Matches.Where(m => m.Id == matchId), cancellationToken)).SingleOrDefault();

    public async Task<IReadOnlySet<Guid>> ListUninvitableAsync(Guid matchId, CancellationToken cancellationToken)
    {
        var ids = await context.MatchRequests
            .Where(r => r.MatchId == matchId
                        && (r.Status == RequestStatus.Pending
                            || (r.Type == RequestType.Invitation && r.Status == RequestStatus.Rejected)))
            .Select(r => r.PlayerId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return ids.ToHashSet();
    }

    /// <summary>
    /// Maç satırından öneri bilgisine tek projeksiyon: aday listesi, tek maç ve (Dilim 27) havuzun maçları aynı tanımı kullanır.
    /// </summary>
    /// <param name="heldAfter">Dilim 35: bundan sonra başlayan maçta haftalık kadronun yeri tutulur. Boşsa sayılmaz (organizatörün gözü).</param>
    internal async Task<IReadOnlyList<SuggestionMatchRow>> ProjectAsync(
        IQueryable<Match> matches, CancellationToken cancellationToken, DateTimeOffset? heldAfter = null)
    {
        var rows = await matches
            .Select(m => new
            {
                m.Id,
                m.Type,
                m.StartsAt,
                m.Capacity,
                Guests = m.Guests.Count(),
                RosterIds = m.Participations.OrderBy(p => p.JoinedAt).Select(p => p.PlayerId).ToList(),
                m.FormationA,
                m.FormationB,
                // Dilim 27: kadronun hatları. Üye: organizatörün koyduğu hat, yoksa tercih ettiği pozisyon. +1: koyulan hat, yoksa yazılan
                // pozisyon; ikisi de yoksa hiçbir hattı doldurmaz (null, aşağıda atılır).
                MemberLines = m.Participations
                    .Select(p => p.Line ?? context.PlayerProfiles.Where(pp => pp.UserId == p.PlayerId).Select(pp => (Position?)pp.PreferredPosition).FirstOrDefault())
                    .ToList(),
                GuestLines = m.Guests.Select(g => g.Line ?? g.Position).ToList(),
                VenueId = m.Venue!.Id,
                VenueName = m.Venue.Name,
                m.Venue.DistrictId,
                DistrictName = m.Venue.District!.Name,
                m.Venue.District.ProvinceId,
                m.PricePerPlayer,
                m.Tempo,
                Squad = context.Squads.Where(s => s.Id == m.SquadId)
                    .Select(s => new Halisaha.Application.Queries.Squads.SquadBadge(s.Id, s.Name, s.Color)).FirstOrDefault(),
                HeldSpots = heldAfter != null && m.StartsAt > heldAfter
                    ? context.MatchRequests.Count(r => r.MatchId == m.Id && r.Source == RequestSource.Weekly && r.Status == RequestStatus.Pending)
                    : 0,
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(r => new SuggestionMatchRow(
            r.Id, r.Type, r.StartsAt, r.Capacity, r.Guests, r.RosterIds, r.FormationA, r.FormationB,
            [.. r.MemberLines.Concat(r.GuestLines).OfType<Position>()],
            r.VenueId, r.VenueName, r.DistrictId, r.DistrictName, r.ProvinceId)
        {
            PricePerPlayer = r.PricePerPlayer,
            Tempo = r.Tempo,
            Squad = r.Squad,
            HeldSpots = r.HeldSpots,
        })];
    }
}
