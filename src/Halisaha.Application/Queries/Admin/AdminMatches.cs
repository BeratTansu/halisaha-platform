using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Queries.Admin;

public enum AdminMatchWhen
{
    Upcoming,
    Past,
    Cancelled,
}

/// <summary>Veritabanındaki hâliyle bir maç satırı; görünen durumu handler domain kuralıyla hesaplar.</summary>
public sealed record AdminMatchRow(
    Guid Id, DateTimeOffset StartsAt, MatchType Type, MatchStatus Status, int Capacity, int RosterCount, int GuestCount, int VenueId, string VenueName,
    bool VenueIsActive, string DistrictName, Guid OrganizerId, string OrganizerName, bool RepeatsWeekly);

public sealed record AdminMatchPage(IReadOnlyList<AdminMatchRow> Items, int UpcomingCount, int PastCount, int CancelledCount);

/// <param name="MemberId">Yalnızca bu üyenin açtığı ya da kadrosunda olduğu maçlar.</param>
public sealed record AdminMatchFilter(
    IReadOnlyList<string> Words, AdminMatchWhen When, int? VenueId, Guid? MemberId, int Skip, int Take);

public sealed record AdminMatchResult(AdminMatchRow Match, MatchState State, int Filled);

public sealed record AdminMatchList(
    IReadOnlyList<AdminMatchResult> Items, int Page, int PageSize, int Total, int UpcomingCount, int PastCount, int CancelledCount);

public sealed record AdminMatchPlayer(Guid UserId, string FullName, bool IsOrganizer, bool IsDeleted, Attendance Attendance);

/// <summary>Maçın tamamı, salt okunur. Kadro sohbeti yok; yalnızca bildirilen mesaj Şikâyetler'de görünür.</summary>
public sealed record AdminMatchDetail(
    AdminMatchRow Match, string? Description, int? PricePerPlayer, DateTimeOffset CreatedAt, DateTimeOffset? CancelledAt, DateTimeOffset? CompletedAt,
    int? ScoreA, int? ScoreB, int PendingRequests, IReadOnlyList<AdminMatchPlayer> Players, IReadOnlyList<string?> Guests);

public sealed record AdminMatchDetailResult(AdminMatchDetail Detail, MatchState State, int Filled);

public sealed record ListAdminMatchesQuery(string? Search, AdminMatchWhen? When, int? VenueId, Guid? MemberId, int? Page, int? PageSize);

public sealed class ListAdminMatchesQueryValidator : AbstractValidator<ListAdminMatchesQuery>
{
    public ListAdminMatchesQueryValidator()
    {
        RuleFor(q => q.Search).MaximumLength(AdminPaging.MaxSearchLength);
        RuleFor(q => q.When).IsInEnum();
        RuleFor(q => q.VenueId).GreaterThan(0);
        RuleFor(q => q.Page).InclusiveBetween(1, AdminPaging.MaxPage);
        RuleFor(q => q.PageSize).InclusiveBetween(1, AdminPaging.MaxPageSize);
    }
}

/// <summary>
/// <c>GET /api/admin/matches</c> (Dilim 36b): yaklaşanlar en yakın üstte, geçmiş ve iptaller en yeni üstte. Arama saha, ilçe ve
/// organizatör adında.
/// </summary>
public sealed class ListAdminMatchesHandler(IValidator<ListAdminMatchesQuery> validator, IAdminQueries admin, TimeProvider timeProvider)
{
    public async Task<AdminMatchList> HandleAsync(ListAdminMatchesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        var (page, pageSize, when) = (query.Page ?? 1, query.PageSize ?? AdminPaging.DefaultPageSize, query.When ?? AdminMatchWhen.Upcoming);
        var now = timeProvider.GetUtcNow();
        var found = await admin.ListMatchesAsync(
            new AdminMatchFilter(AdminPaging.Words(query.Search), when, query.VenueId, query.MemberId, (page - 1) * pageSize, pageSize), now, cancellationToken);
        var total = when switch
        {
            AdminMatchWhen.Upcoming => found.UpcomingCount,
            AdminMatchWhen.Past => found.PastCount,
            _ => found.CancelledCount,
        };
        return new AdminMatchList(
            [.. found.Items.Select(m => new AdminMatchResult(m, StateOf(m, now), Filled(m)))],
            page, pageSize, total, found.UpcomingCount, found.PastCount, found.CancelledCount);
    }

    internal static int Filled(AdminMatchRow match) => match.RosterCount + match.GuestCount;

    internal static MatchState StateOf(AdminMatchRow match, DateTimeOffset now) =>
        MatchStates.Of(match.Status, match.StartsAt, Match.CountMissing(match.Capacity, match.GuestCount, match.RosterCount), now);
}

public sealed record GetAdminMatchQuery(Guid MatchId);

public sealed class GetAdminMatchHandler(IAdminQueries admin, TimeProvider timeProvider)
{
    public async Task<AdminMatchDetailResult> HandleAsync(GetAdminMatchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var detail = await admin.GetMatchAsync(query.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        return new AdminMatchDetailResult(
            detail, ListAdminMatchesHandler.StateOf(detail.Match, timeProvider.GetUtcNow()), ListAdminMatchesHandler.Filled(detail.Match));
    }
}
