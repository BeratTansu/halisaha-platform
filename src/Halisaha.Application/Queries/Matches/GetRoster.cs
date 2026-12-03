using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Queries.Matches;

/// <summary>Kadrodaki bir oyuncu, herkesin göreceği hâliyle; <paramref name="IsMe"/> yalnızca isteyen için doğru.</summary>
public sealed record RosterPlayerResult(string DisplayName, Position Position, bool IsOrganizer, bool IsMe);

/// <summary>Kadro: platform üyeleri ve adı olmayan dışarıdan gelenlerin sayısı.</summary>
public sealed record MatchRosterResult(IReadOnlyList<RosterPlayerResult> Players, int ExternalPlayerCount);

/// <summary>
/// Giriş yapmış herkes aynı kadroyu görür; tek fark <c>isMe</c> (Dilim 13): "sen" yazmak için. ActorId token'dan gelir.
/// </summary>
public sealed record GetRosterQuery(Guid MatchId, Guid ActorId);

public sealed class GetRosterHandler(IMatchQueries matches)
{
    /// <summary>İptal edilmiş ve bitmiş maçın kadrosu da döner. Yoksa 404 <c>match.not_found</c>.</summary>
    public async Task<MatchRosterResult> HandleAsync(GetRosterQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        return await matches.GetRosterAsync(query.MatchId, query.ActorId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
    }
}
