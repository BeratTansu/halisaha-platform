using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Friends;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="IReportStore"/>
internal sealed class ReportStore(HalisahaDbContext context) : IReportStore
{
    public async Task<bool> AreAcquaintedAsync(Guid reporterId, Guid reportedId, DateTimeOffset sharedMatchSince, CancellationToken cancellationToken)
    {
        var (a, b) = Friendship.Order(reporterId, reportedId);
        var participations = context.Set<MatchParticipation>();
        return await context.Friendships.AnyAsync(f => f.UserAId == a && f.UserBId == b, cancellationToken)
            // Engellediğin biri de tanıdığındır (bildirim engeli zaten koyar; "Engellediklerim"den yeniden bildirilebilir).
            || await context.UserBlocks.AnyAsync(x => x.BlockerId == reporterId && x.BlockedId == reportedId, cancellationToken)
            || await context.FriendRequests.AnyAsync(r => r.SenderId == reportedId && r.RecipientId == reporterId, cancellationToken)
            || await (from match in context.Matches
                      where match.StartsAt >= sharedMatchSince
                            && participations.Any(p => p.MatchId == match.Id && p.PlayerId == reporterId)
                            && participations.Any(p => p.MatchId == match.Id && p.PlayerId == reportedId)
                      select match.Id).AnyAsync(cancellationToken);
    }

    public Task<bool> HasOpenReportAsync(Guid reporterId, Guid reportedId, CancellationToken cancellationToken) =>
        context.Reports.AnyAsync(r => r.ReporterId == reporterId && r.ReportedId == reportedId && r.ReviewedAt == null, cancellationToken);

    public Task<int> CountSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken) =>
        context.Reports.CountAsync(r => r.ReporterId == reporterId && r.CreatedAt >= since, cancellationToken);

    public async Task<IReadOnlyList<AdminReportResult>> ListAsync(bool openOnly, int take, CancellationToken cancellationToken) =>
        await (from report in context.Reports
               where !openOnly || report.ReviewedAt == null
               join reported in context.Users on report.ReportedId equals reported.Id
               from reporter in context.Users.Where(u => u.Id == report.ReporterId).DefaultIfEmpty()
               orderby report.CreatedAt descending, report.Id
               select new AdminReportResult(
                   report.Id,
                   reporter != null ? reporter.FirstName + " " + reporter.LastName : null,
                   report.ReportedId,
                   reported.FirstName + " " + reported.LastName,
                   report.Reason,
                   report.Note,
                   report.CreatedAt,
                   report.ReviewedAt)
               {
                   MessageText = report.MessageText,
                   ReportedOpenReports = context.Reports.Count(r => r.ReportedId == report.ReportedId && r.ReviewedAt == null),
                   ReportedSuspended = context.PlayerProfiles.Any(p => p.UserId == report.ReportedId && p.SuspendedAt != null),
               })
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<Report?> GetAsync(Guid reportId, CancellationToken cancellationToken) =>
        context.Reports.SingleOrDefaultAsync(r => r.Id == reportId, cancellationToken);

    public async Task<IReadOnlyList<Report>> GetOpenAboutAsync(Guid reportedId, CancellationToken cancellationToken) =>
        await context.Reports.Where(r => r.ReportedId == reportedId && r.ReviewedAt == null).OrderBy(r => r.Id).ToListAsync(cancellationToken);

    public void Add(Report report) => context.Reports.Add(report);

    // Parti 2: askı kaydının dayanağı (ReportIds dizisinde) olan bildirim, kayıt yaşadıkça kalır (= ANY(...) alt sorgusu).
    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        context.Reports
            .Where(r => r.CreatedAt < cutoff && !context.Suspensions.Any(s => s.ReportIds.Contains(r.Id)))
            .ExecuteDeleteAsync(cancellationToken);
}
