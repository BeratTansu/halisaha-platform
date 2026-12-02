using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Queries.Venues;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>
/// Maç sorguları tek SQL komutu: saha, ilçe ve il JOIN ile, organizatör Identity tablosundan JOIN ile, kadro sayısı
/// alt sorguyla gelir. Entity ve kadro belleğe yüklenmez, change tracker'a girmez.
/// </summary>
internal sealed class MatchQueries(HalisahaDbContext context) : IMatchQueries
{
    public Task<MatchSnapshot?> GetAsync(Guid matchId, CancellationToken cancellationToken) =>
        (from match in context.Matches
         join organizer in context.Users on match.OrganizerUserId equals organizer.Id
         where match.Id == matchId
         select new MatchSnapshot(
             match.Id,
             match.Type,
             match.Status,
             match.StartsAt,
             match.Capacity,
             match.ExternalPlayerCount,
             match.Participations.Count(),
             match.Description,
             // G1: "Ahmet Y." SQL'de kurulur; tam soyadı veritabanından hiç çıkmaz, yanlışlıkla bir cevaba da sızamaz.
             organizer.FirstName + " " + organizer.LastName.Substring(0, 1) + ".",
             new VenueResult(
                 match.Venue!.Id,
                 match.Venue.Name,
                 match.Venue.Address,
                 match.Venue.Latitude,
                 match.Venue.Longitude,
                 match.Venue.IsActive,
                 new LocationSummary(match.Venue.District!.Id, match.Venue.District.Name),
                 new LocationSummary(match.Venue.District.Province!.Id, match.Venue.District.Province.Name))))
        .SingleOrDefaultAsync(cancellationToken);
}
