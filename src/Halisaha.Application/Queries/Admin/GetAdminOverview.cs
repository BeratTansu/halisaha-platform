using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Availability;

namespace Halisaha.Application.Queries.Admin;

/// <summary>Bir haftanın toplamı. <see cref="Index"/> 0 en eski hafta. Boş hafta sorgudan gelmez, handler sıfırla doldurur.</summary>
public sealed record AdminWeekCount(int Index, int Count);

/// <summary>Son 30 günde maç oynanan saha.</summary>
public sealed record AdminBusyVenue(int VenueId, string Name, string DistrictName, int Matches);

/// <summary>Oyuncusu olan ama açık sahası olmayan ilçe: orada maç açılamaz.</summary>
public sealed record AdminDistrictWithoutVenue(int DistrictId, string DistrictName, int ProvinceId, string ProvinceName, int Members);

/// <summary>Özet'in ham sayıları.</summary>
public sealed record AdminOverviewResult(
    int OpenReports,
    DateTimeOffset? OldestOpenReportAt,
    int MatchesAtClosedVenues,
    int Members,
    int NewMembers,
    int SuspendedMembers,
    int UpcomingMatches,
    int OpenSpots,
    int ActiveVenues,
    int ClosedVenues,
    IReadOnlyList<AdminWeekCount> MatchWeeks,
    IReadOnlyList<AdminWeekCount> MemberWeeks,
    IReadOnlyList<AdminBusyVenue> BusyVenues,
    IReadOnlyList<AdminDistrictWithoutVenue> DistrictsWithoutVenue)
{
    /// <summary>Dilim 36c: karar bekleyen saha önerisi.</summary>
    public int PendingSuggestions { get; init; }
}

/// <summary>Grafikte bir hafta: Pazartesi'nin tarihi (Türkiye), o hafta başlayan maç ve kayıt olan üye.</summary>
public sealed record AdminWeek(DateOnly StartsOn, int Matches, int NewMembers);

public sealed record AdminOverview(AdminOverviewResult Totals, IReadOnlyList<AdminWeek> Weeks);

public sealed record GetAdminOverviewQuery;

/// <summary><c>GET /api/admin/overview</c> (Dilim 36a).</summary>
public sealed class GetAdminOverviewHandler(IAdminQueries admin, TimeProvider timeProvider)
{
    /// <summary>Bu hafta ve önceki yedi hafta.</summary>
    public const int Weeks = 8;

    /// <summary>"Yeni üye" kaç gün.</summary>
    public const int NewMemberDays = 7;

    /// <summary>"En çok maç olan sahalar" kaç gün.</summary>
    public const int BusyVenueDays = 30;

    /// <summary>Kısa listelerde (sahalar, ilçeler) en çok kaç satır.</summary>
    public const int MaxListed = 5;

    public async Task<AdminOverview> HandleAsync(GetAdminOverviewQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var now = timeProvider.GetUtcNow();
        var firstMonday = FirstMonday(AvailabilityClock.Today(now));
        var midnight = firstMonday.ToDateTime(TimeOnly.MinValue);
        var firstWeek = new DateTimeOffset(midnight, AvailabilityClock.Zone.GetUtcOffset(midnight)).ToUniversalTime();

        var totals = await admin.GetOverviewAsync(now, firstWeek, cancellationToken);
        var matches = totals.MatchWeeks.ToDictionary(w => w.Index, w => w.Count);
        var members = totals.MemberWeeks.ToDictionary(w => w.Index, w => w.Count);
        var weeks = Enumerable.Range(0, Weeks)
            .Select(i => new AdminWeek(firstMonday.AddDays(7 * i), matches.GetValueOrDefault(i), members.GetValueOrDefault(i)))
            .ToList();
        return new AdminOverview(totals, weeks);
    }

    // DayOfWeek'te Pazar 0: Pazartesi'den bu yana geçen gün (Pzt 0 … Paz 6).
    private static DateOnly FirstMonday(DateOnly today) =>
        today.AddDays(-(((int)today.DayOfWeek + 6) % 7) - 7 * (Weeks - 1));
}

public sealed record CountOpenReportsQuery;

/// <summary><c>GET /api/admin/reports/open-count</c>: menüdeki sayı.</summary>
public sealed class CountOpenReportsHandler(IAdminQueries admin)
{
    public Task<int> HandleAsync(CountOpenReportsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return admin.CountOpenReportsAsync(cancellationToken);
    }
}
