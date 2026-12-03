using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Queries.Matches;

/// <summary>Kadrodaki bir oyuncu, herkesin göreceği hâliyle.</summary>
public sealed record RosterPlayerResult(string DisplayName, Position Position, bool IsOrganizer);

/// <summary>Kadro: platform üyeleri ve adı olmayan dışarıdan gelenlerin sayısı.</summary>
public sealed record MatchRosterResult(IReadOnlyList<RosterPlayerResult> Players, int ExternalPlayerCount);

/// <summary>Kullanıcıya özel değil: giriş yapmış herkes aynı kadroyu görür (ActorId taşımaz, L2b).</summary>
public sealed record GetRosterQuery(Guid MatchId);

public sealed class GetRosterHandler(IMatchQueries matches)
{
    /// <summary>İptal edilmiş ve bitmiş maçın kadrosu da döner. Yoksa 404 <c>match.not_found</c>.</summary>
    public async Task<MatchRosterResult> HandleAsync(GetRosterQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await matches.GetRosterAsync(query.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
    }
}
