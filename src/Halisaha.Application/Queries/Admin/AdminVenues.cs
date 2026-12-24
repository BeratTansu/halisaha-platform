using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Venues;

namespace Halisaha.Application.Queries.Admin;

public enum AdminVenueStatus
{
    Active,
    Closed,
}

public enum AdminVenueSort
{
    Name,
    UpcomingMatches,
}

/// <summary>
/// Yönetici tablosunda bir saha: bilgileri ve kapatınca neyi etkileyeceği. <see cref="UpcomingMatches"/> iptal olmaz, oynanır;
/// <see cref="WeeklySeries"/> yeni hafta açmaz (Dilim 35).
/// </summary>
public sealed record AdminVenueResult(VenueResult Venue, int UpcomingMatches, int WeeklySeries, int TotalMatches);

/// <param name="Items">Bu sayfanın sahaları.</param>
/// <param name="ActiveCount">Arama ve bölge süzgecine uyan açık saha; durum süzgecine bakmaz (sekmelerdeki sayı).</param>
/// <param name="ClosedCount">Aynısı, kapalılar.</param>
public sealed record AdminVenuePage(IReadOnlyList<AdminVenueResult> Items, int ActiveCount, int ClosedCount);

public sealed record AdminVenueFilter(
    IReadOnlyList<string> Words, int? ProvinceId, int? DistrictId, AdminVenueStatus? Status, AdminVenueSort Sort, int Skip, int Take);

public sealed record AdminVenueList(IReadOnlyList<AdminVenueResult> Items, int Page, int PageSize, int Total, int ActiveCount, int ClosedCount);

public sealed record ListAdminVenuesQuery(
    string? Search, int? ProvinceId, int? DistrictId, AdminVenueStatus? Status, AdminVenueSort? Sort, int? Page, int? PageSize);

public sealed class ListAdminVenuesQueryValidator : AbstractValidator<ListAdminVenuesQuery>
{
    public const int MaxSearchLength = 100;
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const int MaxPage = 1000;

    public ListAdminVenuesQueryValidator()
    {
        RuleFor(q => q.Search).MaximumLength(MaxSearchLength);
        RuleFor(q => q.ProvinceId).GreaterThan(0);
        RuleFor(q => q.DistrictId).GreaterThan(0);
        RuleFor(q => q.Status).IsInEnum();
        RuleFor(q => q.Sort).IsInEnum();
        RuleFor(q => q.Page).InclusiveBetween(1, MaxPage);
        RuleFor(q => q.PageSize).InclusiveBetween(1, MaxPageSize);
    }
}

/// <summary>
/// <c>GET /api/admin/venues</c> (Dilim 36a): kapalılar dahil. Aramadaki her kelime adda, adreste ya da ilçe adında geçmeli
/// ("moda arena" ve "arena moda" aynı). Toplam sayı döner: tabloda "1–25 / 140" yazar.
/// </summary>
public sealed class ListAdminVenuesHandler(IValidator<ListAdminVenuesQuery> validator, IAdminQueries admin, TimeProvider timeProvider)
{
    public async Task<AdminVenueList> HandleAsync(ListAdminVenuesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await validator.ValidateAndThrowAsync(query, cancellationToken);

        var page = query.Page ?? 1;
        var pageSize = query.PageSize ?? ListAdminVenuesQueryValidator.DefaultPageSize;
        var words = (query.Search ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = await admin.ListVenuesAsync(
            new AdminVenueFilter(words, query.ProvinceId, query.DistrictId, query.Status, query.Sort ?? AdminVenueSort.Name, (page - 1) * pageSize, pageSize),
            timeProvider.GetUtcNow(),
            cancellationToken);

        var total = query.Status switch
        {
            AdminVenueStatus.Active => found.ActiveCount,
            AdminVenueStatus.Closed => found.ClosedCount,
            _ => found.ActiveCount + found.ClosedCount,
        };
        return new AdminVenueList(found.Items, page, pageSize, total, found.ActiveCount, found.ClosedCount);
    }
}

public sealed record GetAdminVenueQuery(int VenueId);

public sealed class GetAdminVenueHandler(IAdminQueries admin, TimeProvider timeProvider)
{
    /// <summary>Kapalı saha da döner. Yoksa 404 <c>venue.not_found</c>.</summary>
    public async Task<AdminVenueResult> HandleAsync(GetAdminVenueQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await admin.GetVenueAsync(query.VenueId, timeProvider.GetUtcNow(), cancellationToken) ?? throw VenueErrors.NotFound();
    }
}
