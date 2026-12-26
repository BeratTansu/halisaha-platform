using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;
using Microsoft.Extensions.Logging;

namespace Halisaha.Application.Commands.Mvp;

/// <summary>
/// Maçın oyuncusuna oy (Dilim 22, N22-8): bir üye (<paramref name="PlayerId"/>) ya da bir +1 (<paramref name="GuestId"/>),
/// tam biri. Oy veren token'dan.
/// </summary>
public sealed record VoteMvpCommand(Guid ActorId, Guid MatchId, Guid? PlayerId, Guid? GuestId);

/// <summary>Şekil: tam bir aday. Kendine oy ve adayın maçta olması domain'de.</summary>
public sealed class VoteMvpCommandValidator : AbstractValidator<VoteMvpCommand>
{
    public VoteMvpCommandValidator()
    {
        RuleFor(c => c)
            .Must(c => new MvpCandidate(c.PlayerId, c.GuestId).IsValid)
            .WithName("candidate")
            .WithMessage("Give exactly one of playerId and guestId.");
    }
}

/// <summary>
/// Sıra: maçı kilitle → bu maçın oyları → MvpPolicy.Vote → ekle → herkes oy verdiyse sonucu açıkla (aynı transaction). Kilit
/// gerekli, çünkü oy maçı değiştirebilir (açıklama): son iki oy aynı anda gelirse ikisi de \"herkes oy verdi\"yi göremeyip
/// açıklamayı kaçırmasın, ya da ikisi birden açıklamasın. Çift tıklamayı (MatchId, VoterId) unique index de durdurur.
/// 400 şekil, kendine oy; 403 kadroda değil; 404 maç yok; 409 tamamlanmamış, oylama kapalı (48 saat ya da açıklandı), oy veren
/// ya da aday \"geldi\" değil, zaten oy verilmiş.
/// </summary>
public sealed class VoteMvpHandler(
    IValidator<VoteMvpCommand> validator,
    IMatchRepository matches,
    IMvpVoteRepository votes,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task HandleAsync(VoteMvpCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await validator.ValidateAndThrowAsync(command, cancellationToken);

        await LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken, async (match, ct) =>
        {
            var now = timeProvider.GetUtcNow();
            var existing = await MvpVotes.OfGameAsync(votes, match, ct);
            var vote = MvpPolicy.Vote(match, command.ActorId, new MvpCandidate(command.PlayerId, command.GuestId), existing, now);
            votes.Add(vote);
            match.RevealMvp([.. existing, vote], now);
        });
    }
}

internal static class MvpVotes
{
    /// <summary>Maçın bütün oyları; bağlı maçta iki takımınki (Karar 42-7).</summary>
    public static async Task<IReadOnlyList<MvpVote>> OfGameAsync(IMvpVoteRepository votes, Match match, CancellationToken cancellationToken) =>
        match.Opponent is { } opponent
            ? [.. await votes.GetForMatchAsync(match.Id, cancellationToken), .. await votes.GetForMatchAsync(opponent.Id, cancellationToken)]
            : await votes.GetForMatchAsync(match.Id, cancellationToken);
}

/// <summary>
/// 48 saati dolan maçların MVP sonucunu açıklar (Dilim 22): arka plan işi çağırır. Her maç kendi transaction'ında ve kilidiyle;
/// biri hata verirse diğerleri yine açıklanır. İki kopya aynı anda çalışsa da zararsız: kilit sıraya sokar, ikinci gelen
/// açıklanmış maçta bir şey yapmaz (Match.RevealMvp bir kez olur).
/// </summary>
public sealed class RevealDueMvpsHandler(
    IMatchRepository matches,
    IMvpVoteRepository votes,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<RevealDueMvpsHandler> logger)
{
    /// <returns>Sonucu açıklanan maç sayısı.</returns>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var due = await votes.GetMatchesDueForRevealAsync(now - MatchRules.MvpVotingWindow, cancellationToken);
        var revealed = 0;

        foreach (var matchId in due)
        {
            try
            {
                await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    var match = await matches.GetForUpdateAsync(matchId, ct) ?? throw MatchQueryErrors.NotFound();
                    if (match.RevealMvp(await MvpVotes.OfGameAsync(votes, match, ct), now))
                    {
                        revealed++;
                    }
                }, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Revealing the MVP of match {MatchId} failed; it will be retried on the next run.", matchId);
            }
        }

        return revealed;
    }
}
