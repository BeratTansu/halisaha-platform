using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Queries.Admin;

public enum AdminActionGroup
{
    Venues,
    Members,
}

public static class AdminActionGroups
{
    private static readonly AdminActionType[] Members =
        [AdminActionType.MemberSuspended, AdminActionType.SuspensionLifted, AdminActionType.ReportReviewed,
            AdminActionType.SquadNameReset, AdminActionType.SquadClosed, AdminActionType.SquadReportDismissed];

    public static AdminActionType[] TypesOf(AdminActionGroup group) =>
        group == AdminActionGroup.Members ? Members : [.. Enum.GetValues<AdminActionType>().Except(Members)];
}

/// <summary>İşlem kaydının bir satırı. Adlar şimdiki adlar: silinen üye "Silinmiş oyuncu" görünür.</summary>
public sealed record AdminActionResult(
    Guid Id, DateTimeOffset CreatedAt, AdminActionType Type, string AdminName, int? VenueId, string? VenueName, Guid? UserId, string? UserName,
    string? Detail);

public sealed record AdminActionList(IReadOnlyList<AdminActionResult> Items, int Page, int PageSize, int Total);

public sealed record ListAdminActionsQuery(AdminActionGroup? Group, int? Page, int? PageSize);

public sealed class ListAdminActionsQueryValidator : AbstractValidator<ListAdminActionsQuery>
{
    public ListAdminActionsQueryValidator()
    {
        RuleFor(q => q.Group).IsInEnum();
        RuleFor(q => q.Page).InclusiveBetween(1, AdminPaging.MaxPage);
        RuleFor(q => q.PageSize).InclusiveBetween(1, AdminPaging.MaxPageSize);
    }
}

/// <summary><c>GET /api/admin/actions</c> (Dilim 36b): en yeni üstte.</summary>
public sealed class ListAdminActionsHandler(IValidator<ListAdminActionsQuery> validator, IAdminActionLog actions)
{
    public async Task<AdminActionList> HandleAsync(ListAdminActionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        var (page, pageSize) = (query.Page ?? 1, query.PageSize ?? AdminPaging.DefaultPageSize);
        var (items, total) = await actions.ListAsync(query.Group, (page - 1) * pageSize, pageSize, cancellationToken);
        return new AdminActionList(items, page, pageSize, total);
    }
}

/// <summary>Panel tablolarının ortak sınırları (Dilim 36b).</summary>
public static class AdminPaging
{
    public const int MaxSearchLength = 100;
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const int MaxPage = 1000;

    public static string[] Words(string? search) =>
        (search ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
