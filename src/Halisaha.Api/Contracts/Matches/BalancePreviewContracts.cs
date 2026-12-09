using Halisaha.Application.Queries.Matches;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// <c>POST /api/matches/{id}/lineup/balance-preview</c> gövdesi (Dilim 18): <c>{ guestLevels: [{ guestId, level }] }</c>, isteğe
/// bağlı. Organizatörün +1'ler için tahmini (1–5); kaydedilmez, yalnızca bu hesapta kullanılır (karar 18-3). Gövdesiz istek de olur.
/// </summary>
public sealed record BalancePreviewRequest(IReadOnlyList<GuestLevelRequest?>? GuestLevels)
{
    public PreviewTeamBalanceQuery ToQuery(Guid actorId, Guid matchId) => new(
        actorId, matchId, GuestLevels?.Select(l => l is null ? null : new GuestLevelEntry(l.GuestId ?? Guid.Empty, l.Level)).ToList());
}

public sealed record GuestLevelRequest(Guid? GuestId, int? Level);

/// <summary>
/// <c>{ roster, differencePercent, goalkeepersA, goalkeepersB, moved }</c>. <c>roster</c> kadro cevabının aynısı, <c>lineup</c>'ı
/// önerilen saha: yerler bu <c>roster</c>'ın <c>players</c> ve <c>guests</c> sırasını taşır (istemci "Uygula"da kendi eski kadrosunu
/// değil bunu kullanır). Açıklama takım düzeyinde: güç farkı yüzdesi, takım başına kaleci, takım değiştiren kişi sayısı.
/// Oyuncu başına güç cevapta yok (karar 18-6).
/// </summary>
public sealed record BalancePreviewResponse(RosterResponse Roster, int DifferencePercent, int GoalkeepersA, int GoalkeepersB, int Moved)
{
    public static BalancePreviewResponse From(TeamBalancePreview preview) => new(
        RosterResponse.From(preview.Roster), preview.DifferencePercent, preview.GoalkeepersA, preview.GoalkeepersB, preview.Moved);
}
