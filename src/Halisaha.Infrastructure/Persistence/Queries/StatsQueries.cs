using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Queries.Stats;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <inheritdoc cref="IStatsQueries"/>
internal sealed class StatsQueries(HalisahaDbContext context) : IStatsQueries
{
    public Task<MatchStatsSnapshot?> GetMatchAsync(Guid matchId, CancellationToken cancellationToken) =>
        (from match in context.Matches
         join organizer in context.Users on match.OrganizerUserId equals organizer.Id
         where match.Id == matchId
         select new MatchStatsSnapshot(
             match.OrganizerUserId,
             organizer.ShortName,
             match.Type,
             match.Status,
             match.CompletedAt,
             match.PlayedLineupSource != null,
             match.ScoreA,
             match.ScoreB,
             (from p in match.Participations
              join user in context.Users on p.PlayerId equals user.Id
              join profile in context.PlayerProfiles on p.PlayerId equals profile.UserId
              orderby p.PlayerId == match.OrganizerUserId descending, p.JoinedAt, p.PlayerId
              select new MatchStatsPlayerRow(
                  p.PlayerId, user.ShortName, p.Attendance, p.PlayedTeam, p.DeclaredGoals, p.DeclaredAssists, p.ApprovedGoals, p.ApprovedAssists)
              {
                  Jersey = profile.JerseyColor != null && profile.JerseyNumber != null
                      ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                      : null,
              }).ToList(),
             match.Guests.OrderBy(g => g.Ordinal)
                 .Select(g => new MatchStatsGuestRow(g.Id, g.DisplayName, g.PlayedTeam, g.Goals, g.Assists)).ToList()))
        .SingleOrDefaultAsync(cancellationToken);

    // Sayılan katılım: tamamlanmış maç, hâlâ "geldi". GetMe ve kadrodaki maç sayısıyla aynı tanım (Dilim 22).
    private IQueryable<PlayedRow> Played =>
        from match in context.Matches
        from p in match.Participations
        where match.Status == MatchStatus.Completed && p.Attendance == Attendance.Present
        select new PlayedRow { Match = match, Participation = p };

    public async Task<IReadOnlyDictionary<Guid, PlayerTotals>> GetTotalsAsync(IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(playerIds);
        var ids = playerIds.Distinct().ToList();
        var rows = await context.PlayerProfiles
            .Where(profile => ids.Contains(profile.UserId))
            .Select(profile => new
            {
                profile.UserId,
                // Skor A takımının gözünden; B takımındaki için ters. Skorsuz maç üçüne de girmez (NULL karşılaştırması).
                Won = Played.Count(x => x.Participation.PlayerId == profile.UserId
                    && (x.Participation.PlayedTeam == Team.A ? x.Match.ScoreA > x.Match.ScoreB : x.Match.ScoreB > x.Match.ScoreA)),
                Drawn = Played.Count(x => x.Participation.PlayerId == profile.UserId && x.Match.ScoreA != null && x.Match.ScoreA == x.Match.ScoreB),
                Lost = Played.Count(x => x.Participation.PlayerId == profile.UserId
                    && (x.Participation.PlayedTeam == Team.A ? x.Match.ScoreA < x.Match.ScoreB : x.Match.ScoreB < x.Match.ScoreA)),
                Matches = Played.Count(x => x.Participation.PlayerId == profile.UserId),
                Goals = Played.Where(x => x.Participation.PlayerId == profile.UserId).Sum(x => x.Participation.ApprovedGoals ?? 0),
                Assists = Played.Where(x => x.Participation.PlayerId == profile.UserId).Sum(x => x.Participation.ApprovedAssists ?? 0),
                Mvps = context.Matches.SelectMany(m => m.Mvps).Count(x => x.PlayerId == profile.UserId),
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.UserId, r => new PlayerTotals(r.Matches, r.Goals, r.Assists, r.Mvps, r.Won, r.Drawn, r.Lost));
    }

    public async Task<IReadOnlyList<PlayedMatchRow>> ListPlayedAsync(Guid playerId, int skip, int take, CancellationToken cancellationToken) =>
        await Played
            .Where(x => x.Participation.PlayerId == playerId)
            .OrderByDescending(x => x.Match.StartsAt).ThenBy(x => x.Match.Id)
            .Skip(skip)
            .Take(take)
            .Select(x => new PlayedMatchRow(
                x.Match.Id, x.Match.StartsAt, x.Match.Venue!.Name, x.Match.Type, x.Participation.PlayedTeam, x.Match.ScoreA, x.Match.ScoreB,
                x.Participation.DeclaredGoals, x.Participation.DeclaredAssists, x.Participation.ApprovedGoals, x.Participation.ApprovedAssists,
                x.Match.Mvps.Any(m => m.PlayerId == playerId)))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RankedPlayerRow>> ListRankedAsync(Guid viewerId, CancellationToken cancellationToken) =>
        await (from profile in context.ActivePlayerProfiles
               join user in context.Users on profile.UserId equals user.Id
               where profile.UserId == viewerId
                     || (profile.ShowProfileToFriends
                         && context.Friendships.Any(f => (f.UserAId == viewerId && f.UserBId == profile.UserId)
                                                      || (f.UserBId == viewerId && f.UserAId == profile.UserId)))
               select new RankedPlayerRow(
                   profile.UserId,
                   user.ShortName,
                   Played.Count(x => x.Participation.PlayerId == profile.UserId),
                   Played.Where(x => x.Participation.PlayerId == profile.UserId).Sum(x => x.Participation.ApprovedGoals ?? 0),
                   Played.Where(x => x.Participation.PlayerId == profile.UserId).Sum(x => x.Participation.ApprovedAssists ?? 0))
               {
                   Jersey = profile.JerseyColor != null && profile.JerseyNumber != null
                       ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                       : null,
               })
            .ToListAsync(cancellationToken);

    private sealed class PlayedRow
    {
        public required Match Match { get; init; }

        public required MatchParticipation Participation { get; init; }
    }
}
