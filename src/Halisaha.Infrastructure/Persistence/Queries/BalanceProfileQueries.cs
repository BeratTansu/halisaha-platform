using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>
/// Dengeleme verisi (Dilim 25), üç SQL komutunda: profiller (cevaplarıyla), özellik puanlarının oyuncu ve özellik başına sayısı ve
/// ortalaması, ve oyuncu başına son oynanan maçlar (alt sorguyla en fazla pencere kadar). En çok 22 kişi; profil özellikleri bellekte domain'in kuralıyla çıkarılır.
/// </summary>
internal sealed class BalanceProfileQueries(HalisahaDbContext context) : IBalanceProfileQueries
{
    public async Task<IReadOnlyDictionary<Guid, BalanceProfileSnapshot>> GetAsync(
        IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(playerIds);
        if (playerIds.Count == 0)
        {
            return new Dictionary<Guid, BalanceProfileSnapshot>();
        }

        var ids = playerIds.Distinct().ToList();
        var participations = context.Set<MatchParticipation>();

        var profiles = await context.PlayerProfiles
            .AsNoTracking()
            .Where(profile => ids.Contains(profile.UserId))
            .ToListAsync(cancellationToken);

        // Oyun puanıyla aynı kural (PlayerStatsQueries): puanlayan da puanlanan da o maçta ŞU AN "geldi".
        var ratings = await context.Ratings
            .Where(r => ids.Contains(r.RateeId)
                && participations.Any(p => p.MatchId == r.MatchId && p.PlayerId == r.RaterId && p.Attendance == Attendance.Present)
                && participations.Any(p => p.MatchId == r.MatchId && p.PlayerId == r.RateeId && p.Attendance == Attendance.Present))
            .SelectMany(r => r.Attributes, (r, a) => new { r.RateeId, a.Attribute, a.Value })
            .GroupBy(x => new { x.RateeId, x.Attribute })
            .Select(g => new { g.Key.RateeId, g.Key.Attribute, Count = g.Count(), Average = g.Average(x => (double)x.Value) })
            .ToListAsync(cancellationToken);

        // Oyuncu başına son maçlar, bir alt sorguyla (PlayerStatsQueries'teki yoklama penceresi gibi). Projeksiyon satır içinde:
        // yardımcı metoda çıkarılırsa EF onu SQL'e çeviremez.
        var played = await context.PlayerProfiles
            .Where(profile => ids.Contains(profile.UserId))
            .Select(profile => new
            {
                profile.UserId,
                Recent = (from participation in participations
                          join match in context.Matches on participation.MatchId equals match.Id
                          where participation.PlayerId == profile.UserId
                                && match.Status == MatchStatus.Completed
                                && match.PlayedLineupSource != null
                                && participation.PlayedTeam != null
                                && participation.PlayedLine != null
                                && participation.PlayedOrder != null
                          orderby match.StartsAt descending, match.Id
                          select new
                          {
                              MatchId = match.Id,
                              Team = participation.PlayedTeam!.Value,
                              Line = participation.PlayedLine!.Value,
                              Order = participation.PlayedOrder!.Value,
                              match.PlayedFormationA,
                              match.PlayedFormationB,
                          })
                         .Take(IBalanceProfileQueries.RecentWindow)
                         .ToList(),
            })
            .ToDictionaryAsync(p => p.UserId, p => p.Recent, cancellationToken);

        return profiles.ToDictionary(profile => profile.UserId, profile =>
        {
            var assessed = profile.Assessment?.Attributes
                ?? PlayerAssessment.Provisional(profile.SkillLevel, profile.PreferredPosition, profile.SecondaryPosition);
            var evidence = ratings
                .Where(r => r.RateeId == profile.UserId)
                .Select(r => new AttributeEvidence(r.Attribute, r.Count, r.Average))
                .ToList();
            var recent = played.GetValueOrDefault(profile.UserId, [])
                .Select(p => (Row: p, Formation: p.Team == Team.A ? p.PlayedFormationA : p.PlayedFormationB))
                .Where(p => p.Formation is not null)
                .Select(p => new PlayedSlotRecord(p.Row.MatchId, p.Row.Team, p.Row.Line, p.Row.Order, p.Formation!))
                .ToList();
            return new BalanceProfileSnapshot(profile.PreferredPosition, profile.SecondaryPosition, profile.Side, assessed, evidence, recent);
        });
    }
}
