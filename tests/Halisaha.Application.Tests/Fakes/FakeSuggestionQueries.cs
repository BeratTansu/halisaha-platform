using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Öneri sorgularının sahtesi: oyuncular ve adaylar elle konur, filtreyi (il, ilişki) gerçek sorgu yapar.</summary>
public sealed class FakeSuggestionQueries : ISuggestionQueries
{
    public List<SuggestionPlayerRow> Players { get; } = [];
    public List<SuggestionMatchRow> Candidates { get; } = [];

    public (Guid PlayerId, int ProvinceId, DateTimeOffset Now, int Take)? ReceivedCandidates { get; private set; }

    public Dictionary<Guid, SuggestionMatchRow> Matches { get; } = [];
    public HashSet<Guid> Uninvitable { get; } = [];

    public Task<SuggestionMatchRow?> GetMatchAsync(Guid matchId, CancellationToken cancellationToken) =>
        Task.FromResult(Matches.GetValueOrDefault(matchId));

    public Task<IReadOnlySet<Guid>> ListUninvitableAsync(Guid matchId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>>(Uninvitable);

    public Task<IReadOnlyList<SuggestionPlayerRow>> GetPlayersAsync(
        IReadOnlyCollection<Guid> playerIds, int recentMatches, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SuggestionPlayerRow>>([.. Players.Where(p => playerIds.Contains(p.PlayerId))]);

    public Task<IReadOnlyList<SuggestionMatchRow>> ListCandidatesAsync(
        Guid playerId, int provinceId, DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        ReceivedCandidates = (playerId, provinceId, now, take);
        return Task.FromResult<IReadOnlyList<SuggestionMatchRow>>([.. Candidates.Take(take)]);
    }
}
