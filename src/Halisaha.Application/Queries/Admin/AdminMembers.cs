using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Queries.Admin;

public enum AdminMemberStatus
{
    Active,
    Suspended,
}

public enum AdminMemberSort
{
    Newest,
    Name,
}

/// <summary>
/// Yönetici tablosunda bir üye (Dilim 36b): tam ad ve hesabın gidişi. Telefon ve e-posta bilerek yok: yönetici işini onlarsız yapar,
/// görmediği veri sızmaz.
/// </summary>
/// <param name="PlayedMatches">Tamamlanan ve "geldi" işaretlenen maçlar.</param>
/// <param name="OrganizedMatches">Açtığı maçlar, iptaller hariç.</param>
public sealed record AdminMemberResult(
    Guid UserId, string FullName, string DistrictName, string ProvinceName, Position Position, DateTimeOffset JoinedAt,
    DateTimeOffset? SuspendedAt, int OpenReports, int PlayedMatches, int OrganizedMatches);

public sealed record AdminMemberPage(IReadOnlyList<AdminMemberResult> Items, int ActiveCount, int SuspendedCount);

public sealed record AdminMemberFilter(IReadOnlyList<string> Words, AdminMemberStatus? Status, AdminMemberSort Sort, int Skip, int Take);

public sealed record AdminMemberList(
    IReadOnlyList<AdminMemberResult> Items, int Page, int PageSize, int Total, int ActiveCount, int SuspendedCount);

/// <summary>Üye hakkındaki bir şikâyet; bildiren burada yok, Şikâyetler'de var.</summary>
public sealed record AdminMemberReport(Guid Id, ReportReason Reason, DateTimeOffset CreatedAt, DateTimeOffset? ReviewedAt);

public sealed record AdminMemberSuspension(
    DateTimeOffset SuspendedAt, string? SuspendedByName, string Note, DateTimeOffset? LiftedAt, string? LiftedByName);

/// <param name="Member">Tablodaki satırın aynısı.</param>
/// <param name="UpcomingMatches">Kadrosunda olduğu yaklaşan maç.</param>
/// <param name="AbsentMatches">"Gelmedi" işaretlendiği maç.</param>
/// <param name="Reports">Hakkındaki son şikâyetler (saklama süresi 180 gün), en yeni üstte.</param>
/// <param name="Suspensions">Askı geçmişi, en yeni üstte.</param>
public sealed record AdminMemberDetail(
    AdminMemberResult Member, int UpcomingMatches, int AbsentMatches, IReadOnlyList<AdminMemberReport> Reports,
    IReadOnlyList<AdminMemberSuspension> Suspensions);

public sealed record ListAdminMembersQuery(string? Search, AdminMemberStatus? Status, AdminMemberSort? Sort, int? Page, int? PageSize);

public sealed class ListAdminMembersQueryValidator : AbstractValidator<ListAdminMembersQuery>
{
    public ListAdminMembersQueryValidator()
    {
        RuleFor(q => q.Search).MaximumLength(AdminPaging.MaxSearchLength);
        RuleFor(q => q.Status).IsInEnum();
        RuleFor(q => q.Sort).IsInEnum();
        RuleFor(q => q.Page).InclusiveBetween(1, AdminPaging.MaxPage);
        RuleFor(q => q.PageSize).InclusiveBetween(1, AdminPaging.MaxPageSize);
    }
}

/// <summary><c>GET /api/admin/members</c>: silinen hesaplar ve yöneticiler yok. Arama adda ve ilçede.</summary>
public sealed class ListAdminMembersHandler(IValidator<ListAdminMembersQuery> validator, IAdminQueries admin)
{
    public async Task<AdminMemberList> HandleAsync(ListAdminMembersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        var (page, pageSize) = (query.Page ?? 1, query.PageSize ?? AdminPaging.DefaultPageSize);
        var found = await admin.ListMembersAsync(
            new AdminMemberFilter(AdminPaging.Words(query.Search), query.Status, query.Sort ?? AdminMemberSort.Newest, (page - 1) * pageSize, pageSize),
            cancellationToken);
        var total = query.Status switch
        {
            AdminMemberStatus.Active => found.ActiveCount,
            AdminMemberStatus.Suspended => found.SuspendedCount,
            _ => found.ActiveCount + found.SuspendedCount,
        };
        return new AdminMemberList(found.Items, page, pageSize, total, found.ActiveCount, found.SuspendedCount);
    }
}

public sealed record GetAdminMemberQuery(Guid UserId);

public sealed class GetAdminMemberHandler(IAdminQueries admin, TimeProvider timeProvider)
{
    public const int MaxReports = 20;

    /// <summary>Silinmiş hesap ve yönetici de 404 <c>player.not_found</c>.</summary>
    public async Task<AdminMemberDetail> HandleAsync(GetAdminMemberQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await admin.GetMemberAsync(query.UserId, timeProvider.GetUtcNow(), cancellationToken) ?? throw PlayerErrors.NotFound();
    }
}
