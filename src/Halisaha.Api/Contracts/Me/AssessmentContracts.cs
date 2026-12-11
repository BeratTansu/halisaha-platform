using Halisaha.Application.Commands.Me;
using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Api.Contracts.Me;

/// <summary>
/// <c>PUT /api/me/assessment</c> gövdesi (Dilim 22): <c>{ preferredPosition, side, secondaryPosition?, answers: { "Pace": 3, … } }</c>.
/// Cevap 1'den başlar, seçeneklerin üstten sırası. Soru adları enum adlarıyla (pozisyon gibi); bilinmeyen ad 400.
/// </summary>
public sealed record SubmitAssessmentRequest(
    Position? PreferredPosition,
    PlayingSide? Side,
    Position? SecondaryPosition,
    Dictionary<AssessmentQuestion, int>? Answers)
{
    public SubmitAssessmentCommand ToCommand(Guid actorId) => new(actorId, PreferredPosition, Side, SecondaryPosition, Answers);
}

/// <summary>
/// <c>GET/PUT /api/me/assessment</c> cevabı (Dilim 22). <c>isPending</c>: bugünkü hatlar için bir cevap eksik; o zaman
/// <c>attributes</c> geçici (hepsi seviye) ve <c>calculation</c> <c>null</c>. <c>attributes[].weight</c>: birinci hattaki
/// ağırlık (kalecide şutun ağırlığı 0). Yalnızca kişinin kendisine.
/// </summary>
public sealed record AssessmentResponse(
    Position PreferredPosition,
    PlayingSide Side,
    Position? SecondaryPosition,
    int SkillLevel,
    bool IsPending,
    DateTimeOffset? AssessedAt,
    IReadOnlyDictionary<AssessmentQuestion, int> Answers,
    IReadOnlyList<AttributeResponse> Attributes,
    CalculationResponse? Calculation)
{
    public static AssessmentResponse From(AssessmentResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new(
            result.PreferredPosition,
            result.Side,
            result.SecondaryPosition,
            result.SkillLevel,
            result.IsPending,
            result.AssessedAt,
            result.Answers,
            AttributeResponse.From(result.Attributes),
            result.Calculation is { } c
                ? new CalculationResponse(c.WeightedAverage, c.FrequencyAdjustment, c.TeamHistoryAdjustment)
                : null);
    }
}

public sealed record AttributeResponse(PlayerAttribute Attribute, int Value, decimal Weight)
{
    public static IReadOnlyList<AttributeResponse> From(IReadOnlyList<AttributeScore> scores) =>
        [.. scores.Select(s => new AttributeResponse(s.Attribute, s.Value, s.Weight))];
}

/// <summary>Seviyenin hesabı: ağırlıklı ortalama ve iki deneyim düzeltmesi; seviye = kırp(toplam) yuvarlanmış.</summary>
public sealed record CalculationResponse(decimal WeightedAverage, decimal FrequencyAdjustment, decimal TeamHistoryAdjustment);
