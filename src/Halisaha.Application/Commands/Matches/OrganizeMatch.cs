using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Commands.Matches;

/// <summary>Kadrodaki oyuncu maçtan ayrılır (başlamadan önce). Organizatör ayrılamaz, iptal eder.</summary>
public sealed record LeaveMatchCommand(Guid ActorId, Guid MatchId);

/// <summary>
/// 404 maç yok; 409 <c>match.organizer_cannot_withdraw</c>, <c>match.not_participant</c>, <c>match.not_open</c>,
/// <c>match.started</c>. Ayrılınca yer açılır: bekleyen bir başvuru artık kabul edilebilir (Dilim 8 kararı A).
/// </summary>
/// <remarks>Karar 42: takım maçından çıkan üyenin cevabı da "yokum" olur; kaptan onu yeniden seçemesin.</remarks>
public sealed class LeaveMatchHandler(IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider, ISquadRepository squads)
{
    public Task HandleAsync(LeaveMatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken,
            async (match, ct) =>
            {
                var now = timeProvider.GetUtcNow();
                if (match.SquadId is { } squadId && match.IsParticipant(command.ActorId)
                    && await squads.GetAsync(squadId, ct) is { IsClosed: false } squad && squad.MemberOf(command.ActorId) is not null)
                {
                    var existing = await squads.GetAnswerAsync(match.Id, command.ActorId, ct);
                    var answer = Domain.Rules.SquadRosters.Answer(match, squad, command.ActorId, existing, isComing: false, now);
                    if (existing is null)
                    {
                        squads.Add(answer);
                    }

                    return;
                }

                match.Withdraw(command.ActorId, now);
            });
    }
}

/// <summary>Organizatör maçı iptal eder (başlamadan önce). Bekleyen başvurular Pending kalır; sebebi maçtan okunur (Karar 9).</summary>
public sealed record CancelMatchCommand(Guid ActorId, Guid MatchId);

/// <summary>
/// 404 maç yok; 403 <c>match.not_organizer</c>; 409 <c>match.not_open</c> (zaten iptal ya da bitmiş: iptal bir olaydır,
/// iki kez olmaz), <c>match.started</c>.
/// </summary>
public sealed class CancelMatchHandler(IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider, ISquadRepository squads)
{
    public Task HandleAsync(CancelMatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken,
            async (match, ct) => match.Cancel(
                command.ActorId, timeProvider.GetUtcNow(), match.SquadId is null ? null : await squads.ListComingAsync(match.Id, ct)));
    }
}

/// <summary>Organizatör maçı tamamlar (başladıktan sonra, en geç 7 gün içinde). Tamamlamak kendi katılımını da beyan eder (Karar 8).</summary>
/// <param name="Score">Dilim 30: isteğe bağlı skor, aynı transaction'da; sonra da girilebilir.</param>
public sealed record CompleteMatchCommand(Guid ActorId, Guid MatchId, Stats.ScoreInput? Score = null);

/// <summary>
/// 404 maç yok; 403 <c>match.not_organizer</c>; 409 <c>match.not_open</c> (iptal edilmiş ya da zaten tamamlanmış),
/// <c>match.not_started</c>, <c>match.completion_window_closed</c>. Tamamlanınca kadro ve kapasite donar, yoklama
/// (48 saat) ve puan (7 gün) pencereleri <c>CompletedAt</c>'ten başlar. Kilit: tamamlama, aynı anda gelen bir
/// iptal ya da yoklamayla sıraya girer; ikinci gelen maçı son hâliyle okur. Dilim 22: o anki saha oynanan kadro olarak
/// kaydedilir; kural tercih edilen pozisyonları ister, onlar kilitten sonra okunur (kadro artık değişmez).
/// </summary>
public sealed class CompleteMatchHandler(
    IMatchRepository matches, IMatchQueries queries, ISquadRepository squads, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(CompleteMatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var score = command.Score?.ToScore();
        return LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken,
            async (match, ct) =>
            {
                var positions = await queries.GetPreferredPositionsAsync(command.MatchId, ct);
                var now = timeProvider.GetUtcNow();
                match.Complete(command.ActorId, positions, now);

                // Karar 42-7: iki takım bu arada uzlaştıysa skor bellidir; maçı kapatmak yine olur.
                if (score is { } value && match.Pairing?.ScoreAgreedAt is null)
                {
                    await Stats.ScoreEntry.WriteAsync(squads, match, command.ActorId, value, now, ct);
                }
            });
    }
}

/// <summary>
/// Organizatör "kaça kaç"ı ve dışarıdan gelen sayısını değiştirir (Dilim 16: kapasite yerine takım büyüklüğü). Değerler
/// nullable: eksik alan 0 olmasın, 400 olsun.
/// </summary>
/// <remarks>
/// Dilim 17: <paramref name="Guests"/> geldiyse +1'ler listeyle değişir (Id'li olan kalır ve adı/pozisyonu güncellenir, Id'siz
/// olan eklenir, listede olmayan çıkar: hangisinin çıkacağını organizatör seçer, G6). Gelmediyse yalnızca sayı: ilk N kalır.
/// </remarks>
public sealed record UpdateMatchCapacityCommand(
    Guid ActorId, Guid MatchId, int? TeamSize, int? ExternalPlayerCount, IReadOnlyList<GuestInput?>? Guests = null);

public sealed class UpdateMatchCapacityCommandValidator : AbstractValidator<UpdateMatchCapacityCommand>
{
    public UpdateMatchCapacityCommandValidator()
    {
        RuleFor(c => c.TeamSize).NotNull();
        RuleFor(c => c.ExternalPlayerCount).NotNull().When(c => c.Guests is null);
        this.ForGuests(c => c.Guests);
        RuleFor(c => c.ExternalPlayerCount)
            .Must((c, count) => count is null || c.Guests is null || count == c.Guests.Count)
            .WithMessage("externalPlayerCount must match the number of guests.");
    }
}

/// <summary>
/// 400 şekil ya da büyüklük kuralı (aralık, karma maçta çift sayı, negatif dışarıdan); 403 organizatör değil; 404 maç
/// yok; 409 maç açık değil, başlamış ya da yeni kapasite kadroya yetmiyor (<c>match.capacity_exceeded</c>). Kapasite
/// kadro sayısına bakar: kilit, bu sırada biri kabul edilirse sayının taze okunmasını sağlar.
/// </summary>
public sealed class UpdateMatchCapacityHandler(
    IValidator<UpdateMatchCapacityCommand> validator,
    IMatchRepository matches,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task HandleAsync(UpdateMatchCapacityCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // Şekil: veritabanına gitmeden.
        await validator.ValidateAndThrowAsync(command, cancellationToken);

        await LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken,
            match =>
            {
                if (command.Guests is null)
                {
                    match.UpdateTeamSize(command.ActorId, command.TeamSize!.Value, command.ExternalPlayerCount!.Value, timeProvider.GetUtcNow());
                }
                else
                {
                    match.UpdateTeamSize(command.ActorId, command.TeamSize!.Value,
                        [.. command.Guests.Select(g => g!.ToEntry())], timeProvider.GetUtcNow());
                }
            });
    }
}
