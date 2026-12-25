using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>
/// Maçlarım. Yaklaşan: kadrodaki maçlarım, açık ve başlamamış. Geçmiş: kadrodaki maçlarımın geri kalanı UNION ALL
/// kaçırdığım davetler, sonra maç ve organizatör bilgisi; sayfa birleşik liste üzerinden kesilir. Her biri tek SQL.
/// </summary>
internal sealed class MyMatchQueries(HalisahaDbContext context) : IMyMatchQueries
{
    public async Task<IReadOnlyList<MyMatchRow>> ListUpcomingAsync(
        Guid playerId, DateTimeOffset now, int skip, int take, CancellationToken cancellationToken)
    {
        var upcoming = from mine in context.Set<MatchParticipation>()
                       join match in context.Matches on mine.MatchId equals match.Id
                       where mine.PlayerId == playerId
                             && match.Status == MatchStatus.Open
                             && match.StartsAt > now
                       select new Entry { MatchId = match.Id, IsMissedInvitation = false, MyAttendance = null };

        return await Page(upcoming, playerId, newestFirst: false, skip, take).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MyMatchRow>> ListPastAsync(
        Guid playerId, DateTimeOffset now, int skip, int take, CancellationToken cancellationToken)
    {
        // Yaklaşanın tam tersi: ikisi birlikte kadrodaki her maçı bir kez kapsar.
        var played = from mine in context.Set<MatchParticipation>()
                     join match in context.Matches on mine.MatchId equals match.Id
                     where mine.PlayerId == playerId
                           && (match.Status != MatchStatus.Open || match.StartsAt <= now)
                     select new Entry { MatchId = match.Id, IsMissedInvitation = false, MyAttendance = mine.Attendance };

        // Cevapsız davet + başlamış maç = kaçırılmış. İptal edilen maçta kaçırılacak bir şey yoktu.
        var missed = from request in context.MatchRequests
                     join match in context.Matches on request.MatchId equals match.Id
                     where request.PlayerId == playerId
                           && request.Type == RequestType.Invitation
                           && request.Status == RequestStatus.Pending
                           && match.Status != MatchStatus.Cancelled
                           && match.StartsAt <= now
                     select new Entry { MatchId = match.Id, IsMissedInvitation = true, MyAttendance = null };

        return await Page(played.Concat(missed), playerId, newestFirst: true, skip, take).ToListAsync(cancellationToken);
    }

    private IQueryable<MyMatchRow> Page(IQueryable<Entry> entries, Guid playerId, bool newestFirst, int skip, int take)
    {
        var joined = from entry in entries
                     join match in context.Matches on entry.MatchId equals match.Id
                     join organizer in context.Users on match.OrganizerUserId equals organizer.Id
                     select new { entry, match, organizer };

        var ordered = newestFirst
            ? joined.OrderByDescending(x => x.match.StartsAt).ThenBy(x => x.match.Id)
            : joined.OrderBy(x => x.match.StartsAt).ThenBy(x => x.match.Id);

        return ordered
            .Skip(skip)
            .Take(take)
            .Select(x => new MyMatchRow(
                x.match.Id,
                x.match.OrganizerUserId == playerId,
                x.entry.IsMissedInvitation,
                x.match.Status,
                x.match.StartsAt,
                x.match.Capacity,
                x.match.Guests.Count(),
                x.match.Participations.Count(),
                x.match.Venue!.Name,
                x.match.Venue.District!.Name,
                // G1: organizatör de "Ad S."
                x.organizer.ShortName,
                x.entry.MyAttendance,
                // Organizatörsem maçıma gelen bekleyen başvurular (Dilim 14); aynı komutta alt sorgu.
                x.match.OrganizerUserId == playerId
                    ? context.MatchRequests.Count(r => r.MatchId == x.match.Id
                        && r.Type == RequestType.Application && r.Status == RequestStatus.Pending)
                    : 0,
                context.Squads.Where(s => s.Id == x.match.SquadId)
                    .Select(s => new Halisaha.Application.Queries.Squads.SquadBadge(s.Id, s.Name, s.Color)).FirstOrDefault()));
    }

    // UNION ALL'un iki kolu aynı şekli taşır; maç bilgisi birleşimden sonra bir kez eklenir. Kurucu değil nesne
    // başlatıcı: EF kurucuyla kurulan tipi SQL'e çeviremez ("client projection"), başlatıcıyı çevirir.
    private sealed class Entry
    {
        public Guid MatchId { get; init; }
        public bool IsMissedInvitation { get; init; }
        public Attendance? MyAttendance { get; init; }
    }
}
