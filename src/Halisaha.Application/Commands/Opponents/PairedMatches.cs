using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;
using Microsoft.Extensions.Logging;

namespace Halisaha.Application.Commands.Opponents;

public sealed record SeekOpponentCommand(Guid ActorId, Guid MatchId, bool Seek);

/// <summary>Sahası hazır takım maçını "Rakip bul"a koyar ya da çeker. 403 <c>squad.not_manager</c>; 409 <c>match.cannot_seek_opponent</c>.</summary>
public sealed class SeekOpponentHandler(GameSteps steps)
{
    public Task HandleAsync(SeekOpponentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunAsync(command.ActorId, command.MatchId, (game, _) =>
        {
            game.Mine.SeekOpponent(command.Seek, game.Now);
            return Task.CompletedTask;
        }, cancellationToken);
    }
}

public sealed record ConfirmVenueCommand(Guid ActorId, Guid MatchId);

/// <summary>"Sahayı tuttum". 403 <c>squad.not_manager</c>, <c>match.not_venue_booker</c>; 409 <c>match.not_paired</c>.</summary>
public sealed class ConfirmVenueHandler(GameSteps steps)
{
    public Task HandleAsync(ConfirmVenueCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunPairedAsync(command.ActorId, command.MatchId, (pairing, game, _) =>
        {
            pairing.ConfirmVenue(game.Mine, command.ActorId, game.TheirManagers, game.Now);
            return Task.CompletedTask;
        }, cancellationToken);
    }
}

public sealed record ProposeChangeCommand(Guid ActorId, Guid MatchId, int? VenueId, DateTimeOffset? StartsAt);

/// <summary>Bağlı maçın saatini ya da sahasını değiştirmeyi önerir (42-5). 409 <c>match_change.pending</c>, <c>squad.match_too_close</c>.</summary>
public sealed class ProposeChangeHandler(GameSteps steps, OfferSteps offers)
{
    public async Task HandleAsync(ProposeChangeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command is not { VenueId: { } venueId, StartsAt: { } startsAt })
        {
            throw DomainException.Validation("match_change.incomplete", "Send both the venue and the time.");
        }

        await offers.EnsureVenueAsync(venueId, cancellationToken);
        await steps.RunPairedAsync(command.ActorId, command.MatchId, async (pairing, game, ct) =>
        {
            pairing.ProposeChange(game.Mine, command.ActorId, venueId, startsAt, game.TheirManagers, game.Now);
            await offers.EnsureFreeAsync(game.Mine.SquadId!.Value, startsAt, game.Mine.Id, ct);
        }, cancellationToken);
    }
}

public sealed record AnswerChangeCommand(Guid ActorId, Guid MatchId, bool Accept);

/// <summary>Karşının önerisini kabul eder; ya da reddeder, kendi önerisiyse geri çeker. İki maç aynı anda değişir.</summary>
public sealed class AnswerChangeHandler(GameSteps steps, OfferSteps offers, ISquadRepository squads, IMatchRequestRepository requests)
{
    public Task HandleAsync(AnswerChangeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunPairedAsync(command.ActorId, command.MatchId, async (pairing, game, ct) =>
        {
            if (!command.Accept)
            {
                pairing.DropChange(game.Mine, command.ActorId, game.TheirManagers, game.Now);
                return;
            }

            var waiting = new Dictionary<Guid, IReadOnlyCollection<Guid>>();
            foreach (var match in pairing.Matches)
            {
                waiting[match.Id] = [.. (await requests.GetPendingPlayerIdsAsync(match.Id, ct)).Union(await squads.ListComingAsync(match.Id, ct))];
            }

            pairing.AcceptChange(game.Mine, command.ActorId, waiting, game.Now);
            await offers.EnsureVenueAsync(game.Mine.VenueId, ct);
            foreach (var match in pairing.Matches)
            {
                await offers.EnsureFreeAsync(match.SquadId!.Value, match.StartsAt, match.Id, ct);
            }
        }, cancellationToken);
    }
}

public sealed record ApproveScoreCommand(Guid ActorId, Guid MatchId);

/// <summary>Karşının yazdığı skoru onaylar (42-7). Yanlışsa kendi skorunu yazar: <c>PUT …/score</c>. 409 <c>score.none_pending</c>, <c>score.already_agreed</c>.</summary>
public sealed class ApproveScoreHandler(GameSteps steps)
{
    public Task HandleAsync(ApproveScoreCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunPairedAsync(command.ActorId, command.MatchId, (pairing, game, _) =>
        {
            pairing.ApproveScore(game.Mine, command.ActorId, game.Now);
            return Task.CompletedTask;
        }, cancellationToken);
    }
}

/// <param name="TheirManagers">Rakip takımın yöneticileri; rakip yoksa boş.</param>
public sealed record TeamGame(Match Mine, Squad Squad, IReadOnlyCollection<Guid> TheirManagers, DateTimeOffset Now);

/// <summary>
/// Bağlı maçın ortak iskeleti: iki takım, sonra iki maç kilitlenir (maç kilidi karşısını da alır). Yapabilen: maçın organizatörü ve takımın
/// yöneticileri (403 <c>squad.not_manager</c>).
/// </summary>
public sealed class GameSteps(
    ISquadRepository squads, IMatchRepository matches, IOpponentRepository opponents, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task RunAsync(Guid actorId, Guid matchId, Func<TeamGame, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await squads.LockAsync(await opponents.ListSquadIdsOfGameAsync(matchId, ct), ct);
            var match = await matches.GetForUpdateAsync(matchId, ct) ?? throw MatchQueryErrors.NotFound();
            await change(await LoadAsync(squads, match, actorId, timeProvider.GetUtcNow(), ct), ct);
        }, cancellationToken);

    public Task RunPairedAsync(
        Guid actorId, Guid matchId, Func<MatchPairing, TeamGame, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        RunAsync(actorId, matchId, (game, ct) => change(game.Mine.Pairing ?? throw OfferErrors.NotPaired(), game, ct), cancellationToken);

    /// <summary>Maçı zaten kilitlemiş komut için (tamamlama, skor).</summary>
    internal static async Task<TeamGame> LoadAsync(
        ISquadRepository squads, Match match, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var squad = match.SquadId is { } squadId
            ? await squads.GetAsync(squadId, cancellationToken) ?? throw new InvalidOperationException($"Team {squadId} is missing.")
            : throw SquadErrors.NotSquadMatch();
        if (!match.IsOrganizer(actorId) && (squad.IsClosed || !squad.IsManager(actorId)))
        {
            throw SquadErrors.NotManager();
        }

        var theirs = match.Opponent?.SquadId is { } other ? await squads.GetAsync(other, cancellationToken) : null;
        return new TeamGame(match, squad, theirs is { IsClosed: false } ? theirs.Managers : [], now);
    }
}

/// <summary>Saha hâlâ tutulmadıysa 24 saat kala, bir kez. Arka plan işi.</summary>
public sealed class SendBookingRemindersHandler(
    IOpponentRepository opponents, ISquadRepository squads, IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider,
    ILogger<SendBookingRemindersHandler> logger)
{
    public Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return PairedJobs.RunAsync(
            ct => opponents.ListBookingReminderDueAsync(now, now + MatchPairing.BookingReminderBefore, ct), matches, unitOfWork, logger,
            async (match, ct) =>
            {
                var squad = await squads.GetAsync(match.SquadId!.Value, ct);
                var active = await squads.ListActiveMembersAsync(match.SquadId.Value, ct);
                return match.Pairing!.RemindBooking([.. (squad?.Managers ?? []).Where(active.Contains)], now);
            }, cancellationToken);
    }
}

/// <summary>Yazılan skora 48 saat ses çıkmadıysa kabul eder (42-7). Arka plan işi.</summary>
public sealed class AcceptSilentScoresHandler(
    IOpponentRepository opponents, IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider, ILogger<AcceptSilentScoresHandler> logger)
{
    public Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return PairedJobs.RunAsync(
            ct => opponents.ListSilentScoresAsync(now - MatchPairing.ScoreSilence, ct), matches, unitOfWork, logger,
            (match, _) => Task.FromResult(match.Pairing!.AcceptSilence(now)), cancellationToken);
    }
}

/// <summary>Süresi geçmiş ilanlar, 30 günlük teklifler ve iptalle çözülmüş bağlar.</summary>
public sealed class CleanUpOpponentDataHandler(IOpponentRepository opponents, TimeProvider timeProvider)
{
    public Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return opponents.DeleteObsoleteAsync(now - SquadAd.Retention, now - SquadOffer.Retention, cancellationToken);
    }
}

internal static class PairedJobs
{
    /// <summary>Her maç kendi transaction'ında: birinin hatası ötekini durdurmaz, bir sonraki turda yeniden denenir.</summary>
    public static async Task<int> RunAsync(
        Func<CancellationToken, Task<IReadOnlyList<Guid>>> due, IMatchRepository matches, IUnitOfWork unitOfWork, ILogger logger,
        Func<Match, CancellationToken, Task<bool>> run, CancellationToken cancellationToken)
    {
        var done = 0;
        foreach (var matchId in await due(cancellationToken))
        {
            try
            {
                await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    if (await matches.GetForUpdateAsync(matchId, ct) is { Pairing: not null } match && await run(match, ct))
                    {
                        done++;
                    }
                }, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "The scheduled step for match {MatchId} failed; it will be retried on the next run.", matchId);
            }
        }

        return done;
    }
}
