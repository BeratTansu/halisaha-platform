namespace Halisaha.Domain.Entities;

/// <summary>
/// "Var mısın?" cevabı (Karar 42-6): takım maçında üyenin beyanı. Yer garantisi değildir; kadroyu yönetici seçer. Davetten
/// (<see cref="MatchRequest"/>) ayrı durur: 7 yer için 17 kişiye sorulur, davet sınırı buna uymaz. Maçtan 30 gün sonra silinir.
/// </summary>
public class SquadAnswer
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public Guid MatchId { get; private set; }
    public Guid PlayerId { get; private set; }
    public bool IsComing { get; private set; }
    public DateTimeOffset AnsweredAt { get; private set; }

    private SquadAnswer() { } // EF Core

    internal SquadAnswer(Guid matchId, Guid playerId, bool isComing, DateTimeOffset now) =>
        (MatchId, PlayerId, IsComing, AnsweredAt) = (matchId, playerId, isComing, now);

    internal void Change(bool isComing, DateTimeOffset now) => (IsComing, AnsweredAt) = (isComing, now);
}
