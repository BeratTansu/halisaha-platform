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

        var rows = await context.PlayerProfiles
            .Where(p => ids.Contains(p.UserId) && p.DeletedAt == null)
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
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(r => new SuggestionPlayerRow(
            r.UserId, r.PreferredDistrictId, r.ProvinceId, r.PreferredPosition, r.SkillLevel, r.Recent))];
    }

    public async Task<IReadOnlyList<SuggestionMatchRow>> ListCandidatesAsync(
        Guid playerId, int provinceId, DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        // Katılınabilir: aramadaki tanımın aynısı (MatchQueries.SearchAsync). İlişki yok: organizatör değil, kadroda değil, bu
        // maçta herhangi bir isteği yok. Geri çektiği ya da reddedildiği maçı yeniden önermeyiz: o maçı zaten biliyor.
        var matches = context.Matches
            .Where(m => m.Status == MatchStatus.Open
                        && m.StartsAt > now
                        && m.Capacity > m.Guests.Count() + m.Participations.Count()
                        && m.Venue!.IsActive
                        && m.Venue.District!.ProvinceId == provinceId
                        && m.OrganizerUserId != playerId
                        && !m.Participations.Any(p => p.PlayerId == playerId)
                        && !context.MatchRequests.Any(r => r.MatchId == m.Id && r.PlayerId == playerId))
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Take(take);

        return await ProjectAsync(matches, cancellationToken);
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

    /// <summary>Maç satırından öneri bilgisine tek projeksiyon: aday listesi ve tek maç aynı tanımı kullanır.</summary>
    private async Task<IReadOnlyList<SuggestionMatchRow>> ProjectAsync(IQueryable<Match> matches, CancellationToken cancellationToken)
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
                // Kaleci: organizatörün kaleye koyduğu biri, kalecilik tercih eden bir üye ya da kaleci +1.
                HasGoalkeeper = m.Guests.Any(g => g.Position == Position.Goalkeeper || g.Line == Position.Goalkeeper)
                                || m.Participations.Any(p => p.Line == Position.Goalkeeper
                                    || context.PlayerProfiles.Any(pp => pp.UserId == p.PlayerId && pp.PreferredPosition == Position.Goalkeeper)),
                VenueId = m.Venue!.Id,
                VenueName = m.Venue.Name,
                m.Venue.DistrictId,
                DistrictName = m.Venue.District!.Name,
                m.Venue.District.ProvinceId,
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(r => new SuggestionMatchRow(
            r.Id, r.Type, r.StartsAt, r.Capacity, r.Guests, r.RosterIds, r.HasGoalkeeper,
            r.VenueId, r.VenueName, r.DistrictId, r.DistrictName, r.ProvinceId))];
    }
}
