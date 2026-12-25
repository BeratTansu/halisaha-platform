using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;
using Microsoft.Extensions.Logging;

namespace Halisaha.Application.Commands.Squads;

public sealed record AnswerSquadMatchCommand(Guid ActorId, Guid MatchId, bool? Coming);

public sealed class AnswerSquadMatchCommandValidator : AbstractValidator<AnswerSquadMatchCommand>
{
    public AnswerSquadMatchCommandValidator() => RuleFor(c => c.Coming).NotNull();
}

/// <summary>
/// "Var mısın?" (Karar 42-6). 400 alan yok; 403 <c>profile.required</c>, <c>match.not_squad_member</c>; 404 maç yok; 409 <c>match.not_squad_match</c>,
/// <c>match.not_open</c>, <c>match.started</c>, <c>match.organizer_cannot_withdraw</c>, <c>profile.position_required</c> ("varım" kadroya giden
/// yoldur, kaptan mevkiye bakarak seçer). Maç kilidi yeter: takımdan çıkarma da aynı maçı kilitler.
/// </summary>
public sealed class AnswerSquadMatchHandler(
    IValidator<AnswerSquadMatchCommand> validator, IUserQueries users, ISquadRepository squads, IMatchRepository matches, IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task HandleAsync(AnswerSquadMatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        if (!await users.HasPlayerProfileAsync(command.ActorId, cancellationToken))
        {
            throw ProfileErrors.Required();
        }

        if (command.Coming!.Value && await users.NeedsPositionAsync(command.ActorId, cancellationToken))
        {
            throw ProfileErrors.PositionRequired();
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var match = await matches.GetForUpdateAsync(command.MatchId, ct) ?? throw MatchQueryErrors.NotFound();
            var squad = await SquadOf(match, squads, ct);
            var existing = await squads.GetAnswerAsync(match.Id, command.ActorId, ct);
            var answer = SquadRosters.Answer(match, squad, command.ActorId, existing, command.Coming.Value, timeProvider.GetUtcNow());
            if (existing is null)
            {
                squads.Add(answer);
            }

            // Karar 42-1: iki takımı karşılaşan oyuncu tarafını seçti; öteki takıma verdiği "varım" düşer.
            if (command.Coming.Value && match.Opponent is { } opponent
                && await squads.GetAnswerAsync(opponent.Id, command.ActorId, ct) is { IsComing: true } other)
            {
                SquadRosters.Answer(opponent, await SquadOf(opponent, squads, ct), command.ActorId, other, isComing: false, timeProvider.GetUtcNow());
            }
        }, cancellationToken);
    }

    internal static async Task<Squad> SquadOf(Match match, ISquadRepository squads, CancellationToken cancellationToken) =>
        match.SquadId is { } squadId
            ? await squads.GetAsync(squadId, cancellationToken) ?? throw new InvalidOperationException($"Team {squadId} of match {match.Id} is missing.")
            : throw SquadErrors.NotSquadMatch();
}

public sealed record AnnounceSquadRosterCommand(Guid ActorId, Guid MatchId, IReadOnlyList<Guid>? PlayerIds, bool ListOpenSpots);

public sealed class AnnounceSquadRosterCommandValidator : AbstractValidator<AnnounceSquadRosterCommand>
{
    public AnnounceSquadRosterCommandValidator()
    {
        RuleFor(c => c.PlayerIds).NotNull();
        RuleFor(c => c.PlayerIds!.Count).LessThanOrEqualTo(Squad.MaxMembers).When(c => c.PlayerIds is not null).OverridePropertyName("playerIds");
    }
}

/// <summary>
/// Kadroyu açıklar ya da değiştirir. 400 şekil; 403 <c>squad.not_manager</c>; 404 maç yok; 409 <c>match.not_squad_match</c>,
/// <c>match.player_not_coming</c> (bu arada "yokum" demiş), <c>match.full</c>, <c>match.not_open</c>, <c>match.started</c>. Takım da kilitlenir:
/// aynı anda takımdan çıkan ya da askıya alınan biri kadroya girmesin.
/// </summary>
public sealed class AnnounceSquadRosterHandler(
    IValidator<AnnounceSquadRosterCommand> validator, ISquadRepository squads, IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task HandleAsync(AnnounceSquadRosterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        await SquadMatchLock.RunAsync(squads, matches, unitOfWork, command.MatchId, async (match, squad, ct) =>
            SquadRosters.Announce(
                match, squad, command.ActorId, command.PlayerIds!, (await squads.ListComingAsync(match.Id, ct)).ToHashSet(),
                command.ListOpenSpots, timeProvider.GetUtcNow()), cancellationToken);
    }
}

public sealed record HandOverMatchCommand(Guid ActorId, Guid MatchId, Guid PlayerId);

/// <summary>
/// Maçı başka bir yöneticiye devreder. 403 <c>squad.not_captain</c> (ne organizatör ne kaptan); 404 maç yok; 409
/// <c>match.successor_not_manager</c>, <c>match.full</c> (yeni organizatör kadroda değil, yer yok), <c>match.not_squad_match</c>.
/// </summary>
public sealed class HandOverMatchHandler(ISquadRepository squads, IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(HandOverMatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return SquadMatchLock.RunAsync(squads, matches, unitOfWork, command.MatchId, async (match, squad, ct) =>
        {
            if (!(await squads.ListActiveMembersAsync(squad.Id, ct)).Contains(command.PlayerId))
            {
                throw SquadErrors.SuccessorNotManager();
            }

            var now = timeProvider.GetUtcNow();
            var former = match.OrganizerUserId;
            SquadRosters.HandOver(match, squad, command.ActorId, command.PlayerId, now);

            // Eski organizatör kadroda kalır. Organizatöre "var mısın?" sorulmamıştı: cevabı yazılmazsa kadro değişince seçilemezdi.
            if (former != command.PlayerId && await squads.GetAnswerAsync(match.Id, former, ct) is null)
            {
                squads.Add(SquadRosters.Answer(match, squad, former, existing: null, isComing: true, now));
            }
        }, cancellationToken);
    }
}

internal static class SquadMatchLock
{
    public static Task RunAsync(
        ISquadRepository squads, IMatchRepository matches, IUnitOfWork unitOfWork, Guid matchId,
        Func<Match, Squad, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Maçın takımı sonradan değişmez; kilitten önce okunabilir.
            if (await squads.GetSquadIdOfMatchAsync(matchId, ct) is { } squadId)
            {
                await squads.LockAsync([squadId], ct);
            }

            var match = await matches.GetForUpdateAsync(matchId, ct) ?? throw MatchQueryErrors.NotFound();
            await change(match, await AnswerSquadMatchHandler.SquadOf(match, squads, ct), ct);
        }, cancellationToken);
}

/// <summary>Maça 48 saat kala kadrosu açıklanmamış takım maçlarının yöneticilerini hatırlatır: arka plan işi çağırır, maç başına bir kez.</summary>
public sealed class SendRosterRemindersHandler(
    IMatchScheduleQueries schedule, ISquadRepository squads, IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider,
    ILogger<SendRosterRemindersHandler> logger)
{
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var reminded = 0;
        foreach (var matchId in await schedule.ListRosterReminderDueAsync(now, now + SquadRosters.ReminderBefore, cancellationToken))
        {
            try
            {
                await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    var match = await matches.GetForUpdateAsync(matchId, ct) ?? throw MatchQueryErrors.NotFound();
                    var squad = await AnswerSquadMatchHandler.SquadOf(match, squads, ct);
                    var active = await squads.ListActiveMembersAsync(squad.Id, ct);
                    if (SquadRosters.Remind(match, [.. squad.Managers.Where(active.Contains)], now))
                    {
                        reminded++;
                    }
                }, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Reminding the managers of match {MatchId} failed; it will be retried on the next run.", matchId);
            }
        }

        return reminded;
    }
}

/// <summary>Takım verisinin saklama temizliği (KVKK): cevaplar maçtan 30 gün, bitmiş davet ve bağlantılar 30 gün, cevapsız başvuru 14 gün, reddedilen 30 gün, bildirimler 180 gün sonra.</summary>
public sealed class CleanUpSquadDataHandler(ISquadRepository squads, TimeProvider timeProvider)
{
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return await squads.DeleteEndedApplicationsAsync(squadId: null, playerId: null, now, cancellationToken)
            + await squads.DeleteObsoleteAsync(
                now - SquadAnswer.Retention, now - SquadInvitation.Lifetime, now - ReportPolicy.Retention, cancellationToken);
    }
}
