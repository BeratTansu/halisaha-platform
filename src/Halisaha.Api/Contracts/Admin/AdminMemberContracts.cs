using Halisaha.Application.Queries.Admin;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Admin;

/// <summary>Üye satırı (Dilim 36b). Telefon ve e-posta bilerek yok (testli).</summary>
public sealed record AdminMemberResponse(
    Guid UserId, string FullName, string DistrictName, string ProvinceName, Position Position, DateTimeOffset JoinedAt,
    DateTimeOffset? SuspendedAt, int OpenReports, int PlayedMatches, int OrganizedMatches)
{
    public static AdminMemberResponse From(AdminMemberResult m) => new(
        m.UserId, m.FullName, m.DistrictName, m.ProvinceName, m.Position, m.JoinedAt, m.SuspendedAt, m.OpenReports, m.PlayedMatches,
        m.OrganizedMatches);
}

public sealed record AdminMemberListResponse(
    IReadOnlyList<AdminMemberResponse> Items, int Page, int PageSize, int Total, int ActiveCount, int SuspendedCount)
{
    public static AdminMemberListResponse From(AdminMemberList list) =>
        new([.. list.Items.Select(AdminMemberResponse.From)], list.Page, list.PageSize, list.Total, list.ActiveCount, list.SuspendedCount);
}

public sealed record AdminMemberReportResponse(Guid Id, ReportReason Reason, DateTimeOffset CreatedAt, DateTimeOffset? ReviewedAt);

public sealed record AdminMemberSuspensionResponse(
    DateTimeOffset SuspendedAt, string? SuspendedByName, string Note, DateTimeOffset? LiftedAt, string? LiftedByName);

public sealed record AdminMemberDetailResponse(
    AdminMemberResponse Member, int UpcomingMatches, int AbsentMatches, IReadOnlyList<AdminMemberReportResponse> Reports,
    IReadOnlyList<AdminMemberSuspensionResponse> Suspensions)
{
    public static AdminMemberDetailResponse From(AdminMemberDetail d) => new(
        AdminMemberResponse.From(d.Member),
        d.UpcomingMatches,
        d.AbsentMatches,
        [.. d.Reports.Select(r => new AdminMemberReportResponse(r.Id, r.Reason, r.CreatedAt, r.ReviewedAt))],
        [.. d.Suspensions.Select(s => new AdminMemberSuspensionResponse(s.SuspendedAt, s.SuspendedByName, s.Note, s.LiftedAt, s.LiftedByName))]);
}
