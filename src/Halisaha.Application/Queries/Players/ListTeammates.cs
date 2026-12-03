using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Queries.Players;

/// <summary>
/// Birlikte oynanan bir oyuncu: "Ad S.", pozisyon, kaç maç birlikte, en son ne zaman. PlayerId davet için (Dilim 10).
/// Seviye, özet, iletişim yok: bu liste davet etmek için, değerlendirmek için değil.
/// </summary>
public sealed record TeammateResult(Guid PlayerId, string DisplayName, Position Position, int MatchesTogether, DateTimeOffset LastPlayedAt);

public sealed record ListTeammatesQuery(Guid ActorId);

public sealed class ListTeammatesHandler(ITeammateQueries teammates)
{
    /// <summary>Liste uzunluğu sınırı: davet ekranı bir telefon ekranı, sayfalama gerektirecek kadar uzun liste YAGNI.</summary>
    public const int MaxTeammates = 50;

    public async Task<IReadOnlyList<TeammateResult>> HandleAsync(ListTeammatesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        return await teammates.ListAsync(query.ActorId, MaxTeammates, cancellationToken);
    }
}
