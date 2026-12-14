using Halisaha.Application.Commands.Admin;
using Halisaha.Application.Queries.Admin;

namespace Halisaha.Api.Contracts.Admin;

/// <summary><c>{ userId, fullName, openReports, matchesToCancel, matchesToLeave }</c>: askıya alınırsa ne olur (V1 A alt sayfası).</summary>
public sealed record SuspensionPreviewResponse(Guid UserId, string FullName, int OpenReports, int MatchesToCancel, int MatchesToLeave)
{
    public static SuspensionPreviewResponse From(SuspensionPreview p) => new(p.UserId, p.FullName, p.OpenReports, p.MatchesToCancel, p.MatchesToLeave);
}

/// <summary><c>{ note }</c>: zorunlu iç not, en fazla 280 karakter. Kişiye gösterilmez.</summary>
public sealed record SuspendUserRequest(string? Note);

/// <summary><c>{ cancelledMatches, leftMatches, reviewedReports }</c>: askıyla olanlar.</summary>
public sealed record SuspendUserResponse(int CancelledMatches, int LeftMatches, int ReviewedReports)
{
    public static SuspendUserResponse From(SuspendUserResult r) => new(r.CancelledMatches, r.LeftMatches, r.ReviewedReports);
}

/// <summary><c>{ userId, fullName, suspendedAt, suspendedByName, note, reportCount }</c>: "Askıdakiler"de bir kişi.</summary>
public sealed record ActiveSuspensionResponse(Guid UserId, string FullName, DateTimeOffset SuspendedAt, string? SuspendedByName, string Note, int ReportCount)
{
    public static ActiveSuspensionResponse From(ActiveSuspensionResult r) => new(r.UserId, r.FullName, r.SuspendedAt, r.SuspendedByName, r.Note, r.ReportCount);
}
