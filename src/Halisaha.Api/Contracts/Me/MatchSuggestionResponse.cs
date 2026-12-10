using Halisaha.Api.Contracts.Matches;
using Halisaha.Application.Queries.Suggestions;
using Halisaha.Domain.Rules;

namespace Halisaha.Api.Contracts.Me;

/// <summary>
/// <c>{ match, reasons }</c>: <c>match</c> arama satırıyla aynı biçim, <c>reasons</c> en fazla iki gerekçe
/// (<c>GoalkeeperNeeded</c>, <c>SimilarLevel</c>, <c>SameDistrict</c>, <c>KnowsSomeone</c>, <c>UsualTime</c>, <c>AlmostFull</c>,
/// <c>SameProvince</c>). Puanın kendisi dönmez (karar 20-5).
/// </summary>
public sealed record MatchSuggestionResponse(MatchSummaryResponse Match, IReadOnlyList<FitReason> Reasons)
{
    public static MatchSuggestionResponse From(MatchSuggestionResult suggestion) =>
        new(MatchSummaryResponse.From(suggestion.Match), suggestion.Reasons);
}
