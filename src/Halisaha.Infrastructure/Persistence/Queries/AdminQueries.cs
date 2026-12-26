using System.Linq.Expressions;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Admin;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <inheritdoc cref="IAdminQueries"/>
internal sealed class AdminQueries(HalisahaDbContext context) : IAdminQueries
{
    /// <summary>Kişi bildirimleri ve (Karar 42) adı bildirilmiş takımlar: ikisi aynı sayfada incelenir.</summary>
    public async Task<int> CountOpenReportsAsync(CancellationToken cancellationToken) =>
        await context.Reports.CountAsync(r => r.ReviewedAt == null, cancellationToken)
        + await context.SquadReports.Where(r => r.ReviewedAt == null).Select(r => r.SquadId).Distinct().CountAsync(cancellationToken);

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
            OldestOpenReportAt: await context.Reports.Where(r => r.ReviewedAt == null).Select(r => (DateTimeOffset?)r.CreatedAt)
                .Concat(context.SquadReports.Where(r => r.ReviewedAt == null).Select(r => (DateTimeOffset?)r.CreatedAt))
                .MinAsync(cancellationToken),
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
                .ToListAsync(cancellationToken))
        {
            PendingSuggestions = await context.VenueSuggestions.CountAsync(s => s.Status == VenueSuggestionStatus.Pending, cancellationToken),
        };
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
            new LocationSummary(v.District.Province!.Id, v.District.Province.Name))
        {
            Phone = v.Phone, Cover = v.Cover, TeamSizes = v.TeamSizes, HasShower = v.HasShower, HasParking = v.HasParking,
        },
        context.Matches.Count(m => m.VenueId == v.Id && m.Status == MatchStatus.Open && m.StartsAt > now),
        context.Matches.Count(m => m.VenueId == v.Id && m.RepeatsWeekly),
        context.Matches.Count(m => m.VenueId == v.Id && m.Status != MatchStatus.Cancelled));

    public async Task<AdminMemberPage> ListMembersAsync(AdminMemberFilter filter, CancellationToken cancellationToken)
    {
        var members = context.PlayerProfiles.Where(p => p.DeletedAt == null).Join(context.Users, p => p.UserId, u => u.Id, (p, u) => new Member { Profile = p, User = u });
        foreach (var word in filter.Words.Select(SearchText.Fold))
        {
            members = members.Where(m => SearchText
                .Translate(m.User.FirstName + " " + m.User.LastName + " " + m.Profile.PreferredDistrict!.Name, SearchText.From, SearchText.To)
                .ToLower().Contains(word));
        }

        var active = await members.CountAsync(m => m.Profile.SuspendedAt == null, cancellationToken);
        var suspended = await members.CountAsync(m => m.Profile.SuspendedAt != null, cancellationToken);
        if (filter.Status is { } status)
        {
            var wantSuspended = status == AdminMemberStatus.Suspended;
            members = members.Where(m => (m.Profile.SuspendedAt != null) == wantSuspended);
        }

        var ordered = filter.Sort == AdminMemberSort.Name
            ? members.OrderBy(m => m.User.FirstName).ThenBy(m => m.User.LastName).ThenBy(m => m.User.Id)
            : members.OrderByDescending(m => m.User.CreatedAt).ThenBy(m => m.User.Id);
        var items = await ordered.Skip(filter.Skip).Take(filter.Take).Select(MemberRow()).ToListAsync(cancellationToken);
        return new AdminMemberPage(items, active, suspended);
    }

    public async Task<AdminMemberDetail?> GetMemberAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var member = await context.PlayerProfiles
            .Where(p => p.UserId == userId && p.DeletedAt == null)
            .Join(context.Users, p => p.UserId, u => u.Id, (p, u) => new Member { Profile = p, User = u })
            .Select(MemberRow())
            .SingleOrDefaultAsync(cancellationToken);
        if (member is null)
        {
            return null;
        }

        return new AdminMemberDetail(
            member,
            UpcomingMatches: await context.Matches.CountAsync(
                m => m.Status == MatchStatus.Open && m.StartsAt > now && m.Participations.Any(p => p.PlayerId == userId), cancellationToken),
            AbsentMatches: await context.Matches.CountAsync(
                m => m.Participations.Any(p => p.PlayerId == userId && p.Attendance == Attendance.Absent), cancellationToken),
            Reports: await context.Reports
                .Where(r => r.ReportedId == userId)
                .OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id)
                .Take(GetAdminMemberHandler.MaxReports)
                .Select(r => new AdminMemberReport(r.Id, r.Reason, r.CreatedAt, r.ReviewedAt))
                .ToListAsync(cancellationToken),
            Suspensions: await context.Suspensions
                .Where(s => s.UserId == userId)
                .OrderByDescending(s => s.SuspendedAt).ThenBy(s => s.Id)
                .Select(s => new AdminMemberSuspension(
                    s.SuspendedAt,
                    context.Users.Where(u => u.Id == s.SuspendedById).Select(u => u.FirstName + " " + u.LastName).FirstOrDefault(),
                    s.Note,
                    s.LiftedAt,
                    context.Users.Where(u => u.Id == s.LiftedById).Select(u => u.FirstName + " " + u.LastName).FirstOrDefault()))
                .ToListAsync(cancellationToken));
    }

    public async Task<AdminMatchPage> ListMatchesAsync(AdminMatchFilter filter, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var matches = context.Matches.Join(context.Users, m => m.OrganizerUserId, u => u.Id, (m, u) => new OrganizedMatch { Match = m, Organizer = u });
        if (filter.VenueId is { } venueId)
        {
            matches = matches.Where(x => x.Match.VenueId == venueId);
        }

        if (filter.MemberId is { } memberId)
        {
            matches = matches.Where(x => x.Match.OrganizerUserId == memberId || x.Match.Participations.Any(p => p.PlayerId == memberId));
        }

        foreach (var word in filter.Words.Select(SearchText.Fold))
        {
            matches = matches.Where(x => SearchText
                .Translate(
                    x.Match.Venue!.Name + " " + x.Match.Venue.District!.Name + " " + x.Organizer.FirstName + " " + x.Organizer.LastName,
                    SearchText.From, SearchText.To)
                .ToLower().Contains(word));
        }

        var upcoming = matches.Where(x => x.Match.Status == MatchStatus.Open && x.Match.StartsAt > now);
        var past = matches.Where(x => x.Match.Status == MatchStatus.Completed || (x.Match.Status == MatchStatus.Open && x.Match.StartsAt <= now));
        var cancelled = matches.Where(x => x.Match.Status == MatchStatus.Cancelled);
        var ordered = filter.When switch
        {
            AdminMatchWhen.Upcoming => upcoming.OrderBy(x => x.Match.StartsAt).ThenBy(x => x.Match.Id),
            AdminMatchWhen.Past => past.OrderByDescending(x => x.Match.StartsAt).ThenBy(x => x.Match.Id),
            _ => cancelled.OrderByDescending(x => x.Match.StartsAt).ThenBy(x => x.Match.Id),
        };
        return new AdminMatchPage(
            await ordered.Skip(filter.Skip).Take(filter.Take).Select(MatchRow()).ToListAsync(cancellationToken),
            await upcoming.CountAsync(cancellationToken),
            await past.CountAsync(cancellationToken),
            await cancelled.CountAsync(cancellationToken));
    }

    public async Task<AdminMatchDetail?> GetMatchAsync(Guid matchId, CancellationToken cancellationToken)
    {
        var found = context.Matches.Where(m => m.Id == matchId);
        var row = await found
            .Join(context.Users, m => m.OrganizerUserId, u => u.Id, (m, u) => new OrganizedMatch { Match = m, Organizer = u })
            .Select(MatchRow())
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var rest = await found
            .Select(m => new { m.Description, m.PricePerPlayer, m.CreatedAt, m.CancelledAt, m.CompletedAt, m.ScoreA, m.ScoreB })
            .SingleAsync(cancellationToken);
        return new AdminMatchDetail(
            row, rest.Description, rest.PricePerPlayer, rest.CreatedAt, rest.CancelledAt, rest.CompletedAt, rest.ScoreA, rest.ScoreB,
            PendingRequests: await context.MatchRequests.CountAsync(r => r.MatchId == matchId && r.Status == RequestStatus.Pending, cancellationToken),
            Players: await (from participation in found.SelectMany(m => m.Participations)
                            join user in context.Users on participation.PlayerId equals user.Id
                            join profile in context.PlayerProfiles on participation.PlayerId equals profile.UserId
                            orderby participation.PlayerId == row.OrganizerId descending, participation.JoinedAt, participation.PlayerId
                            select new AdminMatchPlayer(
                                participation.PlayerId,
                                (user.FirstName + " " + user.LastName).Trim(),
                                participation.PlayerId == row.OrganizerId,
                                profile.DeletedAt != null,
                                participation.Attendance))
                .ToListAsync(cancellationToken),
            Guests: await context.MatchGuests.Where(g => g.MatchId == matchId).OrderBy(g => g.Ordinal).Select(g => g.DisplayName).ToListAsync(cancellationToken));
    }

    // EF, birleşimin iki yanını adıyla taşıyan bir ara tür ister; dışarı çıkmaz.
    private sealed class Member
    {
        public required PlayerProfile Profile { get; init; }
        public required ApplicationUser User { get; init; }
    }

    private sealed class OrganizedMatch
    {
        public required Match Match { get; init; }
        public required ApplicationUser Organizer { get; init; }
    }

    private Expression<Func<Member, AdminMemberResult>> MemberRow() => m => new AdminMemberResult(
        m.User.Id,
        m.User.FirstName + " " + m.User.LastName,
        m.Profile.PreferredDistrict!.Name,
        m.Profile.PreferredDistrict.Province!.Name,
        m.Profile.PreferredPosition,
        m.User.CreatedAt,
        m.Profile.SuspendedAt,
        context.Reports.Count(r => r.ReportedId == m.User.Id && r.ReviewedAt == null),
        context.Matches.Count(x => x.Status == MatchStatus.Completed && x.Participations.Any(p => p.PlayerId == m.User.Id && p.Attendance == Attendance.Present)),
        context.Matches.Count(x => x.OrganizerUserId == m.User.Id && x.Status != MatchStatus.Cancelled));

    private static Expression<Func<OrganizedMatch, AdminMatchRow>> MatchRow() => x => new AdminMatchRow(
        x.Match.Id,
        x.Match.StartsAt,
        x.Match.Type,
        x.Match.Status,
        x.Match.Capacity,
        x.Match.Participations.Count(),
        x.Match.Guests.Count(),
        x.Match.VenueId,
        x.Match.Venue!.Name,
        x.Match.Venue.IsActive,
        x.Match.Venue.District!.Name,
        x.Match.OrganizerUserId,
        (x.Organizer.FirstName + " " + x.Organizer.LastName).Trim(),
        x.Match.RepeatsWeekly);

    // Hafta = ilk Pazartesi'den bu yana geçen günün yediye bölümü. Türkiye'de yaz saati yok: her hafta tam yedi gün.
    private static async Task<IReadOnlyList<AdminWeekCount>> WeeksAsync(
        IQueryable<DateTimeOffset> times, DateTimeOffset start, DateTimeOffset end, CancellationToken cancellationToken) =>
        await times
            .Where(at => at >= start && at < end)
            .GroupBy(at => (int)Math.Floor((at - start).TotalDays / 7))
            .Select(g => new AdminWeekCount(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
}
