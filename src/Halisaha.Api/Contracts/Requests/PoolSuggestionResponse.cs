using Halisaha.Application.Queries.Suggestions;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Api.Contracts.Requests;

/// <summary>
/// <c>{ playerId, displayName, positions, recommended, reasons }</c> (Dilim 27, "Müsait" sekmesi): kısa ad ("Ahmet Y."), müsaitlikte
/// seçtiği pozisyonlar (<c>Goalkeeper | Defender | Midfielder | Forward | Any</c>), bu maça "Önerilen" mi ve "X lazım" gerekçeleri.
/// Günler, ilçeler, görünürlük, seviye ve puan dönmez (D4). Davet <c>POST …/invitations</c> ile, <c>source: "Pool"</c>.
/// </summary>
public sealed record PoolSuggestionResponse(
    Guid PlayerId, string DisplayName, IReadOnlyList<PositionSet> Positions, bool Recommended, IReadOnlyList<FitReason> Reasons)
{
    public static PoolSuggestionResponse From(PoolSuggestionResult result) =>
        new(result.PlayerId, result.DisplayName, result.Positions, result.Recommended, result.Reasons);
}
