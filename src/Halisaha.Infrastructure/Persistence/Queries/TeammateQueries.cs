using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Players;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>Benim "geldi" katılımlarım → tamamlanmış maçları → o maçlardaki diğer "geldi"ler, oyuncu başına gruplanır. Tek SQL.</summary>
internal sealed class TeammateQueries(HalisahaDbContext context) : ITeammateQueries
{
    public async Task<IReadOnlyList<TeammateResult>> ListAsync(Guid playerId, int take, CancellationToken cancellationToken)
    {
        var participations = context.Set<MatchParticipation>();

        var rows = from mine in participations
                   join match in context.Matches on mine.MatchId equals match.Id
                   join other in participations on match.Id equals other.MatchId
                   join user in context.Users on other.PlayerId equals user.Id
                   join profile in context.PlayerProfiles on other.PlayerId equals profile.UserId
                   where mine.PlayerId == playerId
                         && mine.Attendance == Attendance.Present
                         // Yedek: "geldi" yalnızca tamamlanmış maçta yazılabilir (RecordAttendance ve Complete), bu satır o
                         // garanti bozulursa diye. Domain akışıyla kırmızıya düşürülemez (sabotajda yeşil kaldı, bilinçli).
                         && match.Status == MatchStatus.Completed
                         && other.PlayerId != playerId
                         && other.Attendance == Attendance.Present
                         // Dilim 17: silinmiş hesap davet listesinde görünmez, davet edilemez.
                         && profile.DeletedAt == null
                         // Dilim 26 (B4): aralarında engel olan (iki yönden biri) listede görünmez.
                         && !context.UserBlocks.Any(b => (b.BlockerId == playerId && b.BlockedId == other.PlayerId)
                                                       || (b.BlockerId == other.PlayerId && b.BlockedId == playerId))
                   group match.StartsAt by new
                   {
                       other.PlayerId,
                       // G1: "Ad S."; soyadın ilk harfi SQL'de kesilir, tam soyadı gruplamaya bile girmez.
                       DisplayName = user.ShortName,
                       profile.PreferredPosition,
                   }
                   into together
                   orderby together.Max() descending, together.Count() descending, together.Key.PlayerId
                   select new TeammateResult(
                       together.Key.PlayerId,
                       together.Key.DisplayName,
                       together.Key.PreferredPosition,
                       together.Count(),
                       together.Max());

        return await rows.Take(take).ToListAsync(cancellationToken);
    }

    // Listeyle aynı tanım; SELECT EXISTS, satır gelmez.
    public Task<bool> PlayedTogetherAsync(Guid playerId, Guid otherId, CancellationToken cancellationToken)
    {
        var participations = context.Set<MatchParticipation>();
        return (from mine in participations
                join match in context.Matches on mine.MatchId equals match.Id
                join other in participations on match.Id equals other.MatchId
                join profile in context.PlayerProfiles on other.PlayerId equals profile.UserId
                where mine.PlayerId == playerId
                      && profile.DeletedAt == null
                      && mine.Attendance == Attendance.Present
                      && match.Status == MatchStatus.Completed
                      && other.PlayerId == otherId
                      && other.PlayerId != playerId
                      && other.Attendance == Attendance.Present
                select match.Id).AnyAsync(cancellationToken);
    }
}
