using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Me;

/// <summary>Listedeki satırın bana göre ne olduğu.</summary>
public enum MyMatchKind
{
    /// <summary>Maçı ben açtım.</summary>
    Organizer = 1,

    /// <summary>Kadrodayım.</summary>
    Player = 2,

    /// <summary>Davet edildim, cevap vermeden maç başladı. Saklanmaz: bekleyen davet + başlamış maç.</summary>
    MissedInvitation = 3,
}

/// <summary>Hangi sekme. Metin, çünkü URL'de taşınır (<c>?when=past</c>).</summary>
public static class MyMatchesWhen
{
    public const string Upcoming = "upcoming";
    public const string Past = "past";
}

/// <summary>Veritabanından gelen ham satır: maçın saklanan gerçekleri. Görünen durumu ve türü handler hesaplar.</summary>
/// <param name="MyAttendance">Kadrodaysam kendi yoklamam (yalnızca geçmişte); kaçırılan davette ve yaklaşanda <c>null</c>.</param>
/// <param name="PendingApplications">
/// Organizatörsem maçıma gelen, cevap bekleyen başvuru sayısı (Dilim 14, Karar 3A); değilsem 0. Davetler sayılmaz: onlarda
/// hamle oyuncuda.
/// </param>
public sealed record MyMatchRow(
    Guid MatchId,
    bool IsOrganizer,
    bool IsMissedInvitation,
    MatchStatus Status,
    DateTimeOffset StartsAt,
    int Capacity,
    int ExternalPlayerCount,
    int RosterCount,
    string VenueName,
    string DistrictName,
    string OrganizerDisplayName,
    Attendance? MyAttendance,
    int PendingApplications,
    Squads.SquadBadge? Squad = null);

/// <param name="PendingApplications">
/// Yalnızca organizatör satırında ve başvuruların hâlâ kabul edilebildiği durumda (Açık, Dolu) 0'dan büyük olabilir:
/// başlamış maçta bekleyen başvuruya kimse cevap veremez, "cevap bekliyor" demek yanlış olurdu.
/// </param>
public sealed record MyMatchResult(
    Guid MatchId,
    MyMatchKind Kind,
    DateTimeOffset StartsAt,
    string VenueName,
    string DistrictName,
    string OrganizerDisplayName,
    MatchState State,
    int MissingPlayers,
    Attendance? MyAttendance,
    int PendingApplications,
    Squads.SquadBadge? Squad = null);

public sealed record MyMatchesResult(IReadOnlyList<MyMatchResult> Items, int Page, int PageSize, bool HasMore);

/// <param name="When"><c>upcoming</c> (varsayılan) ya da <c>past</c>.</param>
public sealed record ListMyMatchesQuery(Guid ActorId, string? When, int? Page, int? PageSize);

public sealed class ListMyMatchesQueryValidator : AbstractValidator<ListMyMatchesQuery>
{
    public ListMyMatchesQueryValidator()
    {
        RuleFor(q => q.When)
            .Must(when => when is null or MyMatchesWhen.Upcoming or MyMatchesWhen.Past)
            .WithMessage($"Use '{MyMatchesWhen.Upcoming}' or '{MyMatchesWhen.Past}'.");

        // Arama ile aynı sınırlar: aynı istemci aynı sayfalamayı kullanır.
        RuleFor(q => q.Page).InclusiveBetween(1, MatchSearchLimits.MaxPage);
        RuleFor(q => q.PageSize).InclusiveBetween(1, MatchSearchLimits.MaxPageSize);
    }
}

/// <summary>
/// Maçlarım (Dilim 10, Karar 3A). Gelen davetler ayrı (<c>/api/me/invitations</c>): o liste "neye cevap vermeliyim",
/// bu liste "hangi maçlardayım". Durum, eksik oyuncu ve "kaçırdın" saklanmaz, saatle hesaplanır.
/// </summary>
public sealed class ListMyMatchesHandler(
    IValidator<ListMyMatchesQuery> validator,
    IMyMatchQueries matches,
    TimeProvider timeProvider)
{
    public async Task<MyMatchesResult> HandleAsync(ListMyMatchesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        await validator.ValidateAndThrowAsync(query, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var page = query.Page ?? 1;
        var pageSize = query.PageSize ?? MatchSearchLimits.DefaultPageSize;
        var (skip, take) = ((page - 1) * pageSize, pageSize + 1); // +1: "sonraki sayfa var mı", COUNT'suz

        var rows = query.When == MyMatchesWhen.Past
            ? await matches.ListPastAsync(query.ActorId, now, skip, take, cancellationToken)
            : await matches.ListUpcomingAsync(query.ActorId, now, skip, take, cancellationToken);

        var items = rows.Take(pageSize).Select(row =>
        {
            var missing = Math.Max(0, Match.CountMissing(row.Capacity, row.ExternalPlayerCount, row.RosterCount));
            var state = MatchStates.Of(row.Status, row.StartsAt, missing, now);
            return new MyMatchResult(
                row.MatchId,
                KindOf(row),
                row.StartsAt,
                row.VenueName,
                row.DistrictName,
                row.OrganizerDisplayName,
                state,
                missing,
                row.MyAttendance,
                row.IsOrganizer && state is (MatchState.Open or MatchState.Full) ? row.PendingApplications : 0,
                row.Squad);
        }).ToList();

        return new MyMatchesResult(items, page, pageSize, HasMore: rows.Count > pageSize);
    }

    private static MyMatchKind KindOf(MyMatchRow row) => row switch
    {
        { IsMissedInvitation: true } => MyMatchKind.MissedInvitation,
        { IsOrganizer: true } => MyMatchKind.Organizer,
        _ => MyMatchKind.Player,
    };
}
