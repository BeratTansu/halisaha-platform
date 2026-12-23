using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Me;

namespace Halisaha.Application.Queries.Stats;

public enum RankBy { Goals = 1, Assists = 2 }

public sealed record RankFriendsQuery(Guid ActorId, RankBy? By);

/// <summary><c>Rank</c>: aynı gol ve asisti olanlar aynı sırada (1, 2, 2, 4).</summary>
public sealed record RankedPlayer(int Rank, Guid UserId, string DisplayName, bool IsMe, int Matches, int Goals, int Assists, JerseySummary? Jersey);

/// <summary>
/// Arkadaşlar arasında sıralama (Dilim 30): gole ya da asiste göre, eşitse öbürü, sonra az maç oynayan. Yalnızca onaylanmış değerler.
/// Profilini gizleyen arkadaş listede yok. 403 <c>profile.required</c>.
/// </summary>
public sealed class RankFriendsHandler(IStatsQueries stats, IUserQueries users)
{
    public async Task<IReadOnlyList<RankedPlayer>> HandleAsync(RankFriendsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await users.HasPlayerProfileAsync(query.ActorId, cancellationToken))
        {
            throw ProfileErrors.Required();
        }

        (int First, int Second) Key(RankedPlayerRow row) => query.By == RankBy.Assists ? (row.Assists, row.Goals) : (row.Goals, row.Assists);

        var rows = (await stats.ListRankedAsync(query.ActorId, cancellationToken))
            .OrderByDescending(r => Key(r).First).ThenByDescending(r => Key(r).Second)
            .ThenBy(r => r.Matches).ThenBy(r => r.DisplayName, StringComparer.Ordinal).ThenBy(r => r.UserId)
            .ToList();
        return [.. rows.Select(r => new RankedPlayer(
            1 + rows.Count(other => Key(other).CompareTo(Key(r)) > 0),
            r.UserId, r.DisplayName, r.UserId == query.ActorId, r.Matches, r.Goals, r.Assists, r.Jersey))];
    }
}
