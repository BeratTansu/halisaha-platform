using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Kurulu cevaplar; hangi anla sorulduğunu saklar.</summary>
internal sealed class FakeMatchScheduleQueries : IMatchScheduleQueries
{
    public List<Guid> WeeklyDue { get; } = [];

    public Dictionary<Guid, WeeklyPlan> Plans { get; } = [];

    public List<Guid> ReminderDue { get; } = [];

    public List<Guid> Unanswered { get; } = [];

    public DateTimeOffset? AskedStartedBefore { get; private set; }

    public (DateTimeOffset Now, DateTimeOffset Until)? AskedReminders { get; private set; }

    public Task<IReadOnlyList<Guid>> ListWeeklyDueAsync(DateTimeOffset startedBefore, CancellationToken cancellationToken)
    {
        AskedStartedBefore = startedBefore;
        return Task.FromResult<IReadOnlyList<Guid>>(WeeklyDue);
    }

    public Task<WeeklyPlan?> GetWeeklyPlanAsync(Guid matchId, CancellationToken cancellationToken) =>
        Task.FromResult(Plans.GetValueOrDefault(matchId));

    public List<Guid> RosterReminderDue { get; } = [];

    public Task<IReadOnlyList<Guid>> ListRosterReminderDueAsync(DateTimeOffset now, DateTimeOffset until, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(RosterReminderDue);

    public Task<IReadOnlyList<Guid>> ListReminderDueAsync(DateTimeOffset now, DateTimeOffset until, CancellationToken cancellationToken)
    {
        AskedReminders = (now, until);
        return Task.FromResult<IReadOnlyList<Guid>>(ReminderDue);
    }

    public Task<IReadOnlyList<Guid>> ListUnansweredAsync(Guid matchId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(Unanswered);
}
