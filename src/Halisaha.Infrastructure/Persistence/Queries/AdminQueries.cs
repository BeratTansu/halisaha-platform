using System.Linq.Expressions;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Admin;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <inheritdoc cref="IAdminQueries"/>
internal sealed class AdminQueries(HalisahaDbContext context) : IAdminQueries
{
    public Task<int> CountOpenReportsAsync(CancellationToken cancellationToken) =>
        context.Reports.CountAsync(r => r.ReviewedAt == null, cancellationToken);

    public async Task<AdminOverviewResult> GetOverviewAsync(DateTimeOffset now, DateTimeOffset firstWeek, CancellationToken cancellationToken)
    {
        var upcoming = context.Matches.Where(m => m.Status == MatchStatus.Open && m.StartsAt > now);
        var newSince = now.AddDays(-GetAdminOverviewHandler.NewMemberDays);
        var busySince = now.AddDays(-GetAdminOverviewHandler.BusyVenueDays);
        var end = firstWeek.AddDays(7 * GetAdminOverviewHandler.Weeks);

        // Üye = oyuncu profili olan, silinmemiş hesap. Yöneticinin profili yok, sayılmaz.
        var joined = context.PlayerProfiles.Where(p => p.DeletedAt == null).Join(context.Users, p => p.UserId, u => u.Id, (_, u) => u.CreatedAt);

        return new AdminOverviewResult(
            OpenReports: await CountOpenReportsAsync(cancellationToken),
            OldestOpenReportAt: await context.Reports.Where(r => r.ReviewedAt == null).MinAsync(r => (DateTimeOffset?)r.CreatedAt, cancellationToken),
            MatchesAtClosedVenues: await upcoming.CountAsync(m => !m.Venue!.IsActive, cancellationToken),
            Members: await context.ActivePlayerProfiles.CountAsync(cancellationToken),
            NewMembers: await joined.CountAsync(at => at > newSince, cancellationToken),
            SuspendedMembers: await context.PlayerProfiles.CountAsync(p => p.DeletedAt == null && p.SuspendedAt != null, cancellationToken),
            UpcomingMatches: await upcoming.CountAsync(cancellationToken),
            OpenSpots: await upcoming.SumAsync(m => Math.Max(m.Capacity - m.Guests.Count() - m.Participations.Count(), 0), cancellationToken),
            ActiveVenues: await context.Venues.CountAsync(v => v.IsActive, cancellationToken),
            ClosedVenues: await context.Venues.CountAsync(v => !v.IsActive, cancellationToken),
            MatchWeeks: await WeeksAsync(
                context.Matches.Where(m => m.Status != MatchStatus.Cancelled).Select(m => m.StartsAt), firstWeek, end, cancellationToken),
            MemberWeeks: await WeeksAsync(joined, firstWeek, end, cancellationToken),
            BusyVenues: await context.Matches
                .Where(m => m.Status != MatchStatus.Cancelled && m.StartsAt > busySince && m.StartsAt <= now)
                .GroupBy(m => new { m.VenueId, m.Venue!.Name, District = m.Venue.District!.Name })
                .Select(g => new { g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count).ThenBy(x => x.Key.Name).ThenBy(x => x.Key.VenueId)
                .Take(GetAdminOverviewHandler.MaxListed)
                .Select(x => new AdminBusyVenue(x.Key.VenueId, x.Key.Name, x.Key.District, x.Count))
                .ToListAsync(cancellationToken),
            DistrictsWithoutVenue: await context.ActivePlayerProfiles
                .Where(p => !context.Venues.Any(v => v.IsActive && v.DistrictId == p.PreferredDistrictId))
                .GroupBy(p => new
                {
                    p.PreferredDistrictId,
                    p.PreferredDistrict!.Name,
                    p.PreferredDistrict.ProvinceId,
                    Province = p.PreferredDistrict.Province!.Name,
                })
                .Select(g => new { g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count).ThenBy(x => x.Key.Name).ThenBy(x => x.Key.PreferredDistrictId)
                .Take(GetAdminOverviewHandler.MaxListed)
                .Select(x => new AdminDistrictWithoutVenue(x.Key.PreferredDistrictId, x.Key.Name, x.Key.ProvinceId, x.Key.Province, x.Count))
                .ToListAsync(cancellationToken));
    }

    public async Task<AdminVenuePage> ListVenuesAsync(AdminVenueFilter filter, DateTimeOffset now, CancellationToken cancellationToken)
    {
        IQueryable<Venue> venues = context.Venues;
        if (filter.DistrictId is { } districtId)
        {
            venues = venues.Where(v => v.DistrictId == districtId);
        }

        if (filter.ProvinceId is { } provinceId)
        {
            venues = venues.Where(v => v.District!.ProvinceId == provinceId);
        }

        foreach (var word in filter.Words.Select(SearchText.Fold))
        {
            venues = venues.Where(v => SearchText
                .Translate(v.Name + " " + v.Address + " " + v.District!.Name, SearchText.From, SearchText.To).ToLower().Contains(word));
        }

        // Sayılar durum süzgecinden önce: sekmeler "Açık 12 · Kapalı 3" yazar, hangisi seçili olursa olsun.
        var active = await venues.CountAsync(v => v.IsActive, cancellationToken);
        var closed = await venues.CountAsync(v => !v.IsActive, cancellationToken);

        if (filter.Status is { } status)
        {
            var isActive = status == AdminVenueStatus.Active;
            venues = venues.Where(v => v.IsActive == isActive);
        }

        // Id son sıralama: sayfalar arasında satır atlanmasın ya da iki kez gelmesin.
        var ordered = filter.Sort == AdminVenueSort.UpcomingMatches
            ? venues.OrderByDescending(v => context.Matches.Count(m => m.VenueId == v.Id && m.Status == MatchStatus.Open && m.StartsAt > now))
                .ThenBy(v => v.Name).ThenBy(v => v.Id)
            : venues.OrderBy(v => v.Name).ThenBy(v => v.Id);

        var items = await ordered.Skip(filter.Skip).Take(filter.Take).Select(Row(now)).ToListAsync(cancellationToken);
        return new AdminVenuePage(items, active, closed);
    }

    public Task<AdminVenueResult?> GetVenueAsync(int venueId, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.Venues.Where(v => v.Id == venueId).Select(Row(now)).SingleOrDefaultAsync(cancellationToken)!;

    private Expression<Func<Venue, AdminVenueResult>> Row(DateTimeOffset now) => v => new AdminVenueResult(
        new VenueResult(
            v.Id,
            v.Name,
            v.Address,
            v.Latitude,
            v.Longitude,
            v.IsActive,
            new LocationSummary(v.District!.Id, v.District.Name),
            new LocationSummary(v.District.Province!.Id, v.District.Province.Name)),
        context.Matches.Count(m => m.VenueId == v.Id && m.Status == MatchStatus.Open && m.StartsAt > now),
        context.Matches.Count(m => m.VenueId == v.Id && m.RepeatsWeekly),
        context.Matches.Count(m => m.VenueId == v.Id && m.Status != MatchStatus.Cancelled));

    // Hafta = ilk Pazartesi'den bu yana geçen günün yediye bölümü. Türkiye'de yaz saati yok: her hafta tam yedi gün.
    private static async Task<IReadOnlyList<AdminWeekCount>> WeeksAsync(
        IQueryable<DateTimeOffset> times, DateTimeOffset start, DateTimeOffset end, CancellationToken cancellationToken) =>
        await times
            .Where(at => at >= start && at < end)
            .GroupBy(at => (int)Math.Floor((at - start).TotalDays / 7))
            .Select(g => new AdminWeekCount(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
}
