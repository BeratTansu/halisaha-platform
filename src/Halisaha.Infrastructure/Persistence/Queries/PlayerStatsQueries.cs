using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>
/// Puan ve güvenilirlik sayımları tek SQL'de: oyuncu başına iki alt sorgu (puan adedi ve ortalaması) ve son N uygun
/// maçın yoklaması. Projeksiyon satır içinde yazılı: yardımcı metoda çıkarılırsa EF onu SQL'e çeviremez (Karar 6 notu).
/// </summary>
internal sealed class PlayerStatsQueries(HalisahaDbContext context) : IPlayerStatsQueries
{
    public async Task<IReadOnlyDictionary<Guid, PlayerStatsSnapshot>> GetAsync(
        IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(playerIds);
        if (playerIds.Count == 0)
        {
            return new Dictionary<Guid, PlayerStatsSnapshot>();
        }

        var ids = playerIds.Distinct().ToList();
        var participations = context.Set<MatchParticipation>();

        // Sayılan puan: puanlayan da puanlanan da o maçta ŞU AN "geldi". Puan yalnızca tamamlanmış maçta verilebilir ve
        // Completed son durumdur, bu yüzden maç durumuna ayrıca bakılmaz.
        var counted = context.Ratings.Where(r =>
            participations.Any(p => p.MatchId == r.MatchId && p.PlayerId == r.RaterId && p.Attendance == Attendance.Present)
            && participations.Any(p => p.MatchId == r.MatchId && p.PlayerId == r.RateeId && p.Attendance == Attendance.Present));

        var rows = await context.PlayerProfiles
            .Where(profile => ids.Contains(profile.UserId))
            .Select(profile => new
            {
                profile.UserId,
                profile.SkillLevel,
                RatingCount = counted.Count(r => r.RateeId == profile.UserId),
                RatingAverage = counted.Where(r => r.RateeId == profile.UserId).Average(r => (double?)r.Score),
                Recent = (from participation in participations
                          join match in context.Matches on participation.MatchId equals match.Id
                          where participation.PlayerId == profile.UserId
                                && match.Status == MatchStatus.Completed
                                && (participation.Attendance == Attendance.Present || participation.Attendance == Attendance.Absent)
                                && match.OrganizerUserId != profile.UserId // E kuralı: kendi maçındaki yoklama sayılmaz
                          orderby match.StartsAt descending, match.Id
                          select participation.Attendance)
                         .Take(MatchRules.ReliabilityWindow)
                         .ToList(),
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.UserId, r => new PlayerStatsSnapshot(r.RatingCount, r.RatingAverage, r.Recent, r.SkillLevel));
    }
}
