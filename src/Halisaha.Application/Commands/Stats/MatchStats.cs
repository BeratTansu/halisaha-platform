using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Matches;
using Halisaha.Domain.Common;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Stats;

/// <summary>Gövdeden gelen iki sayı; eksik alan 0 olmasın diye nullable. Aralığı domain denetler.</summary>
public sealed record StatInput(int? Goals, int? Assists)
{
    internal StatLine ToLine() =>
        Goals is { } goals && Assists is { } assists
            ? new StatLine(goals, assists)
            : throw DomainException.Validation("stats.incomplete", "Send both goals and assists.");
}

public sealed record ScoreInput(int? A, int? B)
{
    internal MatchScore ToScore() =>
        A is { } a && B is { } b
            ? new MatchScore(a, b)
            : throw DomainException.Validation("stats.score_incomplete", "Send the score of both sides.");
}

/// <summary>Organizatör skoru girer ya da düzeltir (Dilim 30).</summary>
public sealed record EnterScoreCommand(Guid ActorId, Guid MatchId, ScoreInput Score);

/// <summary>
/// 400 <c>stats.score_incomplete</c>, <c>stats.invalid_value</c>; 403 <c>match.not_organizer</c>; 404; 409 <c>stats.match_not_completed</c>,
/// <c>stats.window_closed</c> (14 gün), <c>stats.no_lineup</c>, <c>stats.exceeds_score</c> (onaylı gollerin altına inemez).
/// </summary>
/// <remarks>
/// Karar 42-7: rakibi platformda olan maçta takımın her yöneticisi yazar ve skor öteki takımın onayını bekler; aynı skor onay sayılır. 403
/// <c>squad.not_manager</c>, 409 <c>score.already_agreed</c>.
/// </remarks>
public sealed class EnterScoreHandler(IMatchRepository matches, ISquadRepository squads, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(EnterScoreCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var score = command.Score.ToScore();
        return LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken,
            (match, ct) => ScoreEntry.WriteAsync(squads, match, command.ActorId, score, timeProvider.GetUtcNow(), ct));
    }
}

internal static class ScoreEntry
{
    public static async Task WriteAsync(
        ISquadRepository squads, Domain.Entities.Match match, Guid actorId, MatchScore score, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (match.Pairing is not { } pairing)
        {
            StatsPolicy.EnterScore(match, actorId, score, now);
            return;
        }

        var game = await Opponents.GameSteps.LoadAsync(squads, match, actorId, now, cancellationToken);
        pairing.ProposeScore(match, actorId, score.A, score.B, game.TheirManagers, now);
    }
}

/// <summary>Oyuncu kendi golünü ve asistini yazar (Dilim 30). Kimin olduğu token'dan: başkasınınki yazılamaz.</summary>
public sealed record DeclareStatsCommand(Guid ActorId, Guid MatchId, StatInput Stats);

/// <summary>
/// 400 <c>stats.incomplete</c>, <c>stats.invalid_value</c>; 403 <c>stats.not_participant</c>; 404; 409 <c>stats.match_not_completed</c>,
/// <c>stats.window_closed</c> (7 gün), <c>stats.no_lineup</c>, <c>stats.not_present</c>, <c>stats.already_approved</c>. Maç kilidi:
/// organizatörün onayıyla aynı anda gelen değişiklik sıraya girer, onaylanan değer görülen değer olur.
/// </summary>
public sealed class DeclareStatsHandler(IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(DeclareStatsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var line = command.Stats.ToLine();
        return LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken,
            match => StatsPolicy.Declare(match, command.ActorId, line, timeProvider.GetUtcNow()));
    }
}

/// <summary><c>Seen</c>: organizatörün ekranda gördüğü beyan; <c>Approved</c>: onayladığı değer.</summary>
public sealed record ApprovalInput(Guid PlayerId, StatInput Seen, StatInput Approved);

public sealed record GuestStatInput(Guid GuestId, StatInput Stats);

/// <summary>Organizatör beyanları onaylar ya da düzeltir, +1'lerin golünü yazar (Dilim 30). "Hepsi doğru" da bu komut.</summary>
public sealed record ApproveStatsCommand(
    Guid ActorId, Guid MatchId, IReadOnlyList<ApprovalInput> Players, IReadOnlyList<GuestStatInput> Guests);

/// <summary>
/// Hepsi ya da hiçbiri. 400 boş liste, <c>stats.incomplete</c>, <c>stats.invalid_value</c>, <c>stats.duplicate_player</c>; 403
/// <c>match.not_organizer</c>; 404; 409 <c>stats.score_required</c>, <c>stats.exceeds_score</c> (+ <c>overflows</c>),
/// <c>stats.declaration_changed</c>, <c>stats.not_declared</c>, <c>stats.not_present</c>, <c>match.guest_not_found</c>,
/// <c>stats.window_closed</c>, <c>stats.match_not_completed</c>.
/// </summary>
public sealed class ApproveStatsHandler(IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(ApproveStatsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Players.Count + command.Guests.Count == 0)
        {
            throw DomainException.Validation("stats.nothing_to_approve", "Send at least one player or guest.");
        }

        var players = command.Players.Select(p => new StatApproval(p.PlayerId, p.Seen.ToLine(), p.Approved.ToLine())).ToList();
        var guests = command.Guests.Select(g => new GuestStat(g.GuestId, g.Stats.ToLine())).ToList();
        return LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken,
            match => StatsPolicy.Approve(match, command.ActorId, players, guests, timeProvider.GetUtcNow()));
    }
}
