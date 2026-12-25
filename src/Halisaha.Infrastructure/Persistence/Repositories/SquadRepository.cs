using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="ISquadRepository"/>
internal sealed class SquadRepository(HalisahaDbContext context) : ISquadRepository
{
    public async Task LockAsync(IReadOnlyCollection<Guid> squadIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(squadIds);
        if (context.Database.CurrentTransaction is null || context.ChangeTracker.Entries().Any())
        {
            throw new InvalidOperationException("LockAsync needs an open transaction and must run before anything is loaded (see MatchRepository).");
        }

        if (squadIds.Count == 0)
        {
            return;
        }

        var ids = squadIds.Distinct().Order().ToArray();
        await context.Database
            .SqlQuery<int>($"SELECT 1 AS \"Value\" FROM \"Squads\" WHERE \"Id\" = ANY({ids}) ORDER BY \"Id\" FOR NO KEY UPDATE")
            .ToListAsync(cancellationToken);
    }

    public Task<Squad?> GetAsync(Guid squadId, CancellationToken cancellationToken) =>
        context.Squads.Include(s => s.Members).Include(s => s.Removals).SingleOrDefaultAsync(s => s.Id == squadId, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListIdsOfAsync(Guid userId, CancellationToken cancellationToken) =>
        await context.Squads
            .Where(s => s.ClosedAt == null && s.Members.Any(m => m.UserId == userId))
            .OrderBy(s => s.Id)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

    public async Task<(int Memberships, int Captaincies)> CountOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        var roles = await context.Squads
            .Where(s => s.ClosedAt == null)
            .SelectMany(s => s.Members)
            .Where(m => m.UserId == userId)
            .Select(m => m.Role)
            .ToListAsync(cancellationToken);
        return (roles.Count, roles.Count(r => r == SquadRole.Captain));
    }

    public async Task<IReadOnlySet<Guid>> ListActiveMembersAsync(Guid squadId, CancellationToken cancellationToken) =>
        (await (from member in context.Set<SquadMember>()
                join profile in context.ActivePlayerProfiles on member.UserId equals profile.UserId
                where member.SquadId == squadId
                select member.UserId)
            .ToListAsync(cancellationToken)).ToHashSet();

    public Task<bool> IsBlockedWithAnyAsync(Guid userId, IReadOnlyCollection<Guid> others, CancellationToken cancellationToken) =>
        context.UserBlocks.AnyAsync(
            b => (b.BlockerId == userId && others.Contains(b.BlockedId)) || (b.BlockedId == userId && others.Contains(b.BlockerId)),
            cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListUpcomingMatchIdsAsync(
        Guid squadId, Guid? onRoster, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.Matches
            .Where(m => m.SquadId == squadId && m.Status == MatchStatus.Open && m.StartsAt > now
                        && (onRoster == null || m.Participations.Any(p => p.PlayerId == onRoster)))
            .OrderBy(m => m.Id)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);

    public Task<bool> HasMatchNearAsync(
        Guid squadId, DateTimeOffset startsAt, TimeSpan gap, Guid? exceptMatchId, CancellationToken cancellationToken)
    {
        var (after, before) = (startsAt.ToUniversalTime() - gap, startsAt.ToUniversalTime() + gap);
        return context.Matches.AnyAsync(
            m => m.SquadId == squadId && m.Status != MatchStatus.Cancelled && m.StartsAt > after && m.StartsAt < before && m.Id != exceptMatchId,
            cancellationToken);
    }

    public Task<Guid?> GetSquadIdOfMatchAsync(Guid matchId, CancellationToken cancellationToken) =>
        context.Matches.Where(m => m.Id == matchId).Select(m => m.SquadId).SingleOrDefaultAsync(cancellationToken);

    public Task<SquadLink?> GetLinkAsync(Guid linkId, CancellationToken cancellationToken) =>
        context.SquadLinks.SingleOrDefaultAsync(l => l.Id == linkId, cancellationToken);

    public Task RevokeLinksAsync(Guid squadId, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.SquadLinks
            .Where(l => l.SquadId == squadId && l.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(l => l.RevokedAt, now), cancellationToken);

    public async Task<IReadOnlyList<SquadInvitation>> ListInvitationsAsync(Guid squadId, Guid playerId, CancellationToken cancellationToken) =>
        await context.SquadInvitations.Where(i => i.SquadId == squadId && i.PlayerId == playerId).ToListAsync(cancellationToken);

    public Task<SquadInvitation?> GetInvitationAsync(Guid invitationId, CancellationToken cancellationToken) =>
        context.SquadInvitations.SingleOrDefaultAsync(i => i.Id == invitationId, cancellationToken);

    public Task DeleteEndedInvitationsAsync(Guid squadId, Guid playerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var cutoff = now - SquadInvitation.Lifetime;
        return Ended(cutoff).Where(i => i.SquadId == squadId && i.PlayerId == playerId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task DeleteOffersAsync(Guid squadId, CancellationToken cancellationToken)
    {
        await context.SquadInvitations.Where(i => i.SquadId == squadId).ExecuteDeleteAsync(cancellationToken);
        await context.SquadApplications.Where(a => a.SquadId == squadId).ExecuteDeleteAsync(cancellationToken);
        await context.SquadLinks.Where(l => l.SquadId == squadId).ExecuteDeleteAsync(cancellationToken);
        await context.SquadOffers.Where(o => o.FromSquadId == squadId || o.ToSquadId == squadId).ExecuteDeleteAsync(cancellationToken);
        await context.SquadAds.Where(a => a.SquadId == squadId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SquadApplication>> ListApplicationsAsync(Guid squadId, Guid playerId, CancellationToken cancellationToken) =>
        await context.SquadApplications.Where(a => a.SquadId == squadId && a.PlayerId == playerId).ToListAsync(cancellationToken);

    public Task<SquadApplication?> GetApplicationAsync(Guid applicationId, CancellationToken cancellationToken) =>
        context.SquadApplications.SingleOrDefaultAsync(a => a.Id == applicationId, cancellationToken);

    public Task<int> CountPendingApplicationsAsync(Guid playerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var oldest = now - SquadApplication.Lifetime;
        return context.SquadApplications.CountAsync(
            a => a.PlayerId == playerId && a.Status == SquadApplicationStatus.Pending && a.CreatedAt > oldest
                 && context.Squads.Any(s => s.Id == a.SquadId && s.ClosedAt == null),
            cancellationToken);
    }

    public Task<int> DeleteEndedApplicationsAsync(Guid? squadId, Guid? playerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (sentBefore, rejectedBefore) = (now - SquadApplication.Lifetime, now - SquadApplication.WaitAfterRejection);
        return context.SquadApplications
            .Where(a => (squadId == null || a.SquadId == squadId) && (playerId == null || a.PlayerId == playerId)
                        && ((a.Status == SquadApplicationStatus.Pending && a.CreatedAt <= sentBefore)
                            || (a.Status == SquadApplicationStatus.Rejected && a.RespondedAt <= rejectedBefore)))
            .ExecuteDeleteAsync(cancellationToken);
    }

    public Task DeleteApplicationsAsync(Guid squadId, Guid playerId, CancellationToken cancellationToken) =>
        context.SquadApplications.Where(a => a.SquadId == squadId && a.PlayerId == playerId).ExecuteDeleteAsync(cancellationToken);

    public Task<bool> HasPlayedSinceAsync(Guid squadId, Guid playerId, DateTimeOffset since, CancellationToken cancellationToken) =>
        context.Matches.AnyAsync(
            m => m.SquadId == squadId && m.Status == MatchStatus.Completed && m.StartsAt >= since
                 && m.Participations.Any(p => p.PlayerId == playerId && p.Attendance == Attendance.Present),
            cancellationToken);

    public Task<SquadAnswer?> GetAnswerAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken) =>
        context.SquadAnswers.SingleOrDefaultAsync(a => a.MatchId == matchId && a.PlayerId == playerId, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListComingAsync(Guid matchId, CancellationToken cancellationToken) =>
        await (from answer in context.SquadAnswers
               join profile in context.ActivePlayerProfiles on answer.PlayerId equals profile.UserId
               where answer.MatchId == matchId && answer.IsComing
               orderby answer.AnsweredAt, answer.PlayerId
               select answer.PlayerId)
            .ToListAsync(cancellationToken);

    public Task DeleteAnswersAsync(Guid userId, IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken) =>
        context.SquadAnswers.Where(a => a.PlayerId == userId && matchIds.Contains(a.MatchId)).ExecuteDeleteAsync(cancellationToken);

    public async Task<int> DeleteObsoleteAsync(
        DateTimeOffset answersBefore, DateTimeOffset offersEndedBefore, DateTimeOffset reportsBefore, CancellationToken cancellationToken)
    {
        var deleted = await context.SquadAnswers
            .Where(a => context.Matches.Any(m => m.Id == a.MatchId && m.StartsAt < answersBefore))
            .ExecuteDeleteAsync(cancellationToken);
        deleted += await Ended(offersEndedBefore).ExecuteDeleteAsync(cancellationToken);
        deleted += await context.SquadLinks
            .Where(l => l.ExpiresAt < offersEndedBefore || l.RevokedAt < offersEndedBefore)
            .ExecuteDeleteAsync(cancellationToken);
        return deleted + await context.SquadReports.Where(r => r.CreatedAt < reportsBefore).ExecuteDeleteAsync(cancellationToken);
    }

    public Task<bool> HasOpenReportAsync(Guid squadId, Guid reporterId, CancellationToken cancellationToken) =>
        context.SquadReports.AnyAsync(r => r.SquadId == squadId && r.ReporterId == reporterId && r.ReviewedAt == null, cancellationToken);

    public Task<int> CountReportsSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken) =>
        context.SquadReports.CountAsync(r => r.ReporterId == reporterId && r.CreatedAt >= since, cancellationToken);

    public async Task<IReadOnlyList<SquadReport>> ListOpenReportsAsync(Guid squadId, CancellationToken cancellationToken) =>
        await context.SquadReports.Where(r => r.SquadId == squadId && r.ReviewedAt == null).ToListAsync(cancellationToken);

    public void Add(Squad squad) => context.Squads.Add(squad);

    public void Add(SquadLink link) => context.SquadLinks.Add(link);

    public void Add(SquadInvitation invitation) => context.SquadInvitations.Add(invitation);

    public void Add(SquadAnswer answer) => context.SquadAnswers.Add(answer);

    public void Add(SquadReport report) => context.SquadReports.Add(report);

    public void Add(SquadApplication application) => context.SquadApplications.Add(application);

    public void Remove(SquadApplication application) => context.SquadApplications.Remove(application);

    public void Remove(SquadInvitation invitation) => context.SquadInvitations.Remove(invitation);

    // Bekleyen: gönderildiği andan, reddedilen: cevaplandığı andan bu yana süresi geçmiş (SquadInvitation.IsOpenAt ve bekleme kuralı).
    private IQueryable<SquadInvitation> Ended(DateTimeOffset cutoff) =>
        context.SquadInvitations.Where(i =>
            (i.Status == SquadInvitationStatus.Pending && i.CreatedAt <= cutoff)
            || (i.Status == SquadInvitationStatus.Rejected && i.RespondedAt <= cutoff));
}
