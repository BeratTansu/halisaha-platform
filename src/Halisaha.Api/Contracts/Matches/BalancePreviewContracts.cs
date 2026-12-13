using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Rules;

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
/// <c>{ roster, differencePercent, goalkeepersA, goalkeepersB, moved, balance }</c>. <c>roster</c> kadro cevabının aynısı,
/// <c>lineup</c>'ı önerilen saha: yerler bu <c>roster</c>'ın <c>players</c> ve <c>guests</c> sırasını taşır (istemci "Uygula"da kendi
/// eski kadrosunu değil bunu kullanır), iki takımın dizilişi de orada. Açıklama takım düzeyinde: güç farkı yüzdesi, takım başına
/// kaleci, takım değiştiren kişi sayısı; <c>balance</c> dengenin puanı ve beş ölçütü (Dilim 25). Oyuncu başına güç cevapta yok
/// (karar 18-6).
/// </summary>
public sealed record BalancePreviewResponse(
    RosterResponse Roster, int DifferencePercent, int GoalkeepersA, int GoalkeepersB, int Moved, BalanceScoreResponse Balance)
{
    public static BalancePreviewResponse From(TeamBalancePreview preview) => new(
        RosterResponse.From(preview.Roster), preview.DifferencePercent, preview.GoalkeepersA, preview.GoalkeepersB, preview.Moved,
        BalanceScoreResponse.From(preview.Balance));
}

/// <summary>
/// Dengenin puanı (Dilim 25, karar 25-2 A): <c>{ total: 92, criteria: [{ criterion: "Strength", weight: 5, score: 95 }, …] }</c>.
/// Ölçütler önem sırasıyla: Strength, PositionFit, LineMatchup, AttributeBalance, Variety. Puanlar 0–100.
/// </summary>
public sealed record BalanceScoreResponse(int Total, IReadOnlyList<CriterionScoreResponse> Criteria)
{
    public static BalanceScoreResponse From(BalanceScore score) =>
        new(score.Total, [.. score.Criteria.Select(c => new CriterionScoreResponse(c.Criterion, c.Weight, c.Score))]);
}

public sealed record CriterionScoreResponse(BalanceCriterion Criterion, int Weight, int Score);

/// <summary>
/// <c>POST /api/matches/{id}/lineup/balance-score</c> gövdesi (Dilim 25): <c>PUT …/lineup</c>'ın gövdesi (taslak) ve isteğe bağlı
/// <c>guestLevels</c> (önizlemedeki gibi, kaydedilmez).
/// </summary>
public sealed record BalanceScoreRequest(
    string? FormationA,
    string? FormationB,
    IReadOnlyList<LineupPlacementRequest?>? Placements,
    IReadOnlyList<GuestPlacementRequest?>? GuestPlacements = null,
    IReadOnlyList<GuestLevelRequest?>? GuestLevels = null)
{
    public ScoreTeamBalanceQuery ToQuery(Guid actorId, Guid matchId) => new(
        actorId,
        matchId,
        new ArrangeLineupRequest(FormationA, FormationB, Placements, GuestPlacements).ToCommand(actorId, matchId),
        GuestLevels?.Select(l => l is null ? null : new GuestLevelEntry(l.GuestId ?? Guid.Empty, l.Level)).ToList());
}
