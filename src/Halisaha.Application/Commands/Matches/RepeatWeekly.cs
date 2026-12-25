using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Rules;
using Microsoft.Extensions.Logging;

namespace Halisaha.Application.Commands.Matches;

/// <summary>Organizatör maçın her hafta tekrarını açar ya da kapatır (Dilim 35).</summary>
public sealed record SetWeeklyCommand(Guid ActorId, Guid MatchId, bool Enabled);

/// <summary>
/// 404 maç yok; 403 <c>match.not_organizer</c>; 409 <c>match.next_week_opened</c> (anahtar yeni maçta), <c>match.weekly_window_closed</c>.
/// </summary>
public sealed class SetWeeklyHandler(IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(SetWeeklyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken,
            match => match.SetRepeatsWeekly(command.ActorId, command.Enabled, timeProvider.GetUtcNow()));
    }
}

/// <summary>
/// Zamanı gelen haftalık maçların yenisini açar ve eski kadroya sorar (Dilim 35): arka plan işi çağırır. Her maç kendi transaction'ında;
/// biri hata verirse ötekiler yine açılır. Kilit sırası her yerdeki gibi: profiller (Id sırasıyla), sonra maç. İki kopya aynı anda
/// çalışsa da ikinci maç açılmaz: kilitten sonra <c>Match.OpenNextWeek</c> yeniden bakar, unique index de korur.
/// Sorulmayanlar: hesabı silinmiş ya da askıda olan, organizatörle arasında engel olan.
/// </summary>
public sealed class OpenWeeklyMatchesHandler(
    IMatchScheduleQueries schedule,
    IPlayerProfileRepository profiles,
    IFriendQueries friends,
    IMatchRepository matches,
    IMatchRequestRepository requests,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<OpenWeeklyMatchesHandler> logger,
    ISquadRepository squads)
{
    /// <returns>Açılan maç sayısı.</returns>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var opened = 0;
        foreach (var matchId in await schedule.ListWeeklyDueAsync(now - WeeklyMatches.OpensAfterStart, cancellationToken))
        {
            try
            {
                if (await OpenAsync(matchId, now, cancellationToken))
                {
                    opened++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Opening next week's match after {MatchId} failed; it will be retried on the next run.", matchId);
            }
        }

        return opened;
    }

    /// <summary>
    /// Karar 42: takım maçı. Eski kadroya değil bütün takıma sorulur. Takım kapandıysa ya da organizatör artık yönetici değilse tekrar durur.
    /// </summary>
    private async Task<bool> OpenForSquadAsync(Guid matchId, Guid squadId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var opened = false;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var plan = await schedule.GetWeeklyPlanAsync(matchId, ct) ?? throw MatchQueryErrors.NotFound();
            var organizerIsActive = await profiles.LockAsync(plan.OrganizerId, ct) == ProfileLockState.Active;
            await squads.LockAsync([squadId], ct);
            var match = await matches.GetForUpdateAsync(matchId, ct) ?? throw MatchQueryErrors.NotFound();
            var squad = await squads.GetAsync(squadId, ct);
            if (!organizerIsActive || !plan.VenueIsActive || squad is null || squad.IsClosed || !squad.IsManager(plan.OrganizerId))
            {
                match.StopRepeating(tellOrganizer: organizerIsActive, now);
                return;
            }

            if (match.OpenNextWeek(now) is not { } next)
            {
                return;
            }

            SquadRosters.Open(next, squad, [.. await squads.ListActiveMembersAsync(squadId, ct)], now);
            matches.Add(next);
            opened = true;
        }, cancellationToken);
        return opened;
    }

    private async Task<bool> OpenAsync(Guid matchId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await squads.GetSquadIdOfMatchAsync(matchId, cancellationToken) is { } squadId)
        {
            return await OpenForSquadAsync(matchId, squadId, now, cancellationToken);
        }

        var opened = false;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var plan = await schedule.GetWeeklyPlanAsync(matchId, ct) ?? throw MatchQueryErrors.NotFound();
            var regulars = WeeklyMatches.Regulars(plan.OrganizerId, plan.LastRoster, plan.RosterBefore, plan.Removed.ToHashSet());

            var active = new HashSet<Guid>();
            foreach (var playerId in regulars.Append(plan.OrganizerId).Order())
            {
                if (await profiles.LockAsync(playerId, ct) == ProfileLockState.Active)
                {
                    active.Add(playerId);
                }
            }

            var invitable = new List<Guid>();
            foreach (var playerId in regulars.Where(active.Contains))
            {
                if (!await friends.IsBlockedAsync(plan.OrganizerId, playerId, ct))
                {
                    invitable.Add(playerId);
                }
            }

            var match = await matches.GetForUpdateAsync(matchId, ct) ?? throw MatchQueryErrors.NotFound();
            var organizerIsActive = active.Contains(plan.OrganizerId);
            if (!organizerIsActive || !plan.VenueIsActive)
            {
                match.StopRepeating(tellOrganizer: organizerIsActive, now);
                return;
            }

            if (match.OpenNextWeek(now) is not { } next)
            {
                return; // bu arada kapatıldı ya da öteki kopya açtı
            }

            matches.Add(next);
            foreach (var call in RequestPolicy.CallRegulars(next, invitable, now))
            {
                requests.Add(call);
            }

            opened = true;
        }, cancellationToken);
        return opened;
    }
}

/// <summary>
/// Yaklaşan maçları hatırlatır (Dilim 35): arka plan işi çağırır. Maç başına bir kez (<c>Match.ReminderSentAt</c>), her maç kendi
/// transaction'ında ve kilidiyle.
/// </summary>
public sealed class SendMatchRemindersHandler(
    IMatchScheduleQueries schedule,
    IMatchRepository matches,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<SendMatchRemindersHandler> logger)
{
    /// <returns>Hatırlatılan maç sayısı.</returns>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var reminded = 0;
        foreach (var matchId in await schedule.ListReminderDueAsync(now, now + MatchRules.ReminderBefore, cancellationToken))
        {
            try
            {
                await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    var match = await matches.GetForUpdateAsync(matchId, ct) ?? throw MatchQueryErrors.NotFound();
                    if (match.Remind(await schedule.ListUnansweredAsync(matchId, ct), now))
                    {
                        reminded++;
                    }
                }, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Reminding the roster of match {MatchId} failed; it will be retried on the next run.", matchId);
            }
        }

        return reminded;
    }
}
