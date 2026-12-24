using Halisaha.Application.Queries.Admin;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Admin;

/// <summary>
/// İşlem kaydının satırı (Dilim 36b). <c>detail</c>: saha güncellemesinde değişen alanlar ("name,phone"), kapatılan öneride önerilen ad.
/// </summary>
public sealed record AdminActionResponse(
    Guid Id, DateTimeOffset CreatedAt, AdminActionType Type, string AdminName, int? VenueId, string? VenueName, Guid? UserId, string? UserName,
    string? Detail);

public sealed record AdminActionListResponse(IReadOnlyList<AdminActionResponse> Items, int Page, int PageSize, int Total)
{
    public static AdminActionListResponse From(AdminActionList list) => new(
        [.. list.Items.Select(a => new AdminActionResponse(
            a.Id, a.CreatedAt, a.Type, a.AdminName, a.VenueId, a.VenueName, a.UserId, a.UserName, a.Detail))],
        list.Page, list.PageSize, list.Total);
}
