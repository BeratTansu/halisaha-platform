using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <inheritdoc cref="IMatchScheduleQueries"/>
internal sealed class MatchScheduleQueries(HalisahaDbContext context) : IMatchScheduleQueries
{
    public async Task<IReadOnlyList<Guid>> ListWeeklyDueAsync(DateTimeOffset startedBefore, CancellationToken cancellationToken) =>
        await context.Matches
            .Where(m => m.RepeatsWeekly && m.StartsAt <= startedBefore)
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);

    public Task<WeeklyPlan?> GetWeeklyPlanAsync(Guid matchId, CancellationToken cancellationToken) =>
        context.Matches
            .Where(m => m.Id == matchId)
            .Select(m => new WeeklyPlan(
                m.OrganizerUserId,
                m.Venue!.IsActive,
                m.Participations.OrderBy(p => p.JoinedAt).ThenBy(p => p.PlayerId).Select(p => p.PlayerId).ToList(),
                context.Matches.Where(before => before.Id == m.PreviousMatchId).SelectMany(before => before.Participations)
                    .OrderBy(p => p.JoinedAt).ThenBy(p => p.PlayerId).Select(p => p.PlayerId).ToList(),
                context.MatchRequests.Where(r => r.MatchId == m.Id && r.Status == RequestStatus.Removed).Select(r => r.PlayerId).ToList()))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListReminderDueAsync(DateTimeOffset now, DateTimeOffset until, CancellationToken cancellationToken)
    {
        var before = MatchRules.ReminderBefore;
        return await context.Matches
            .Where(m => m.Status == MatchStatus.Open && m.ReminderSentAt == null && m.StartsAt > now && m.StartsAt <= until
                && m.CreatedAt <= m.StartsAt - before)
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListRosterReminderDueAsync(DateTimeOffset now, DateTimeOffset until, CancellationToken cancellationToken)
    {
        var before = SquadRosters.ReminderBefore;
        return await context.Matches
            .Where(m => m.SquadId != null && m.Status == MatchStatus.Open && m.RosterAnnouncedAt == null && m.RosterReminderSentAt == null
                && m.StartsAt > now && m.StartsAt <= until && m.CreatedAt <= m.StartsAt - before)
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListUnansweredAsync(Guid matchId, CancellationToken cancellationToken) =>
        await context.MatchRequests
            .Where(r => r.MatchId == matchId && r.Source == RequestSource.Weekly && r.Status == RequestStatus.Pending)
            .Select(r => r.PlayerId)
            .ToListAsync(cancellationToken);
}
