using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Requests;
using Halisaha.Application.Queries.Squads;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Queries.Me;

/// <summary>"Var mısın?" sorusu: cevap vermediğim yaklaşan takım maçı.</summary>
public sealed record HomeQuestion(
    Guid MatchId, SquadBadge Squad, MatchType Type, int TeamSize, DateTimeOffset StartsAt, string VenueName, string DistrictName,
    int Coming);

/// <summary>Kadrosunu seçebileceğim takım maçı: yöneticiyim, kadro açıklanmadı, en az bir "varım" var.</summary>
public sealed record HomeRosterToChoose(Guid MatchId, SquadBadge Squad, DateTimeOffset StartsAt, int Coming, int Waiting);

/// <summary>Organizatörü olduğum, golleri onayımı bekleyen maç.</summary>
public sealed record HomeStatsToApprove(Guid MatchId, DateTimeOffset StartsAt, string VenueName, int Declarations);

/// <summary>Sıradaki maçım: kadrodayım. Rozet takım maçıysa dolu.</summary>
public sealed record HomeNextMatch(
    Guid MatchId, MatchType Type, int TeamSize, DateTimeOffset StartsAt, string VenueName, string DistrictName, SquadBadge? Squad, bool IsOrganizer,
    int RosterCount, int Capacity);

/// <summary>Yöneticisi olduğum takıma gelen, cevap bekleyen rakip teklifleri (Paket 2).</summary>
public sealed record HomeOffers(SquadBadge Squad, int Count);

/// <summary>Rakibin yazdığı, onayımı bekleyen skor; bizim gözümüzden (Paket 2).</summary>
public sealed record HomeScoreToApprove(Guid MatchId, string OpponentName, int Us, int Them, DateTimeOffset StartsAt);

/// <summary>Yöneticisi olduğum takıma gelen, cevap bekleyen başvurular (Paket 3).</summary>
public sealed record HomeApplications(SquadBadge Squad, int Count);

public sealed record HomeResult(
    HomeNextMatch? Next, int UpcomingMatches, IReadOnlyList<HomeQuestion> Questions, IReadOnlyList<HomeRosterToChoose> RostersToChoose,
    IReadOnlyList<HomeStatsToApprove> StatsToApprove)
{
    public IReadOnlyList<MySquadInvitationResult> SquadInvitations { get; init; } = [];

    public IReadOnlyList<HomeOffers> Offers { get; init; } = [];

    public IReadOnlyList<HomeScoreToApprove> ScoresToApprove { get; init; } = [];

    public IReadOnlyList<HomeApplications> Applications { get; init; } = [];

    /// <summary>Kabul edilebilen maç davetleri; haftalık soru da burada.</summary>
    public IReadOnlyList<MyRequestResult> MatchInvitations { get; init; } = [];
}

public sealed record GetHomeQuery(Guid ActorId);

/// <summary>
/// Ana sayfa (Karar 42-9): sıradaki maçım ve benden cevap bekleyenler, tek istekte. "Bugün yakınında" burada değil: istemci onu aramadan
/// alır, aynı liste iki yerde ayrı hesaplanmasın. Hiçbir şey yazmaz.
/// </summary>
public sealed class GetHomeHandler(ISquadQueries squads, IMatchRequestQueries requests, TimeProvider timeProvider)
{
    public async Task<HomeResult> HandleAsync(GetHomeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        var now = timeProvider.GetUtcNow();
        var home = await squads.GetHomeAsync(query.ActorId, now, cancellationToken);
        var invitations = await MyRequests.ListAsync(requests, timeProvider, query.ActorId, RequestType.Invitation, cancellationToken);
        return home with
        {
            SquadInvitations = await squads.ListMyInvitationsAsync(query.ActorId, now, cancellationToken),
            MatchInvitations = [.. invitations.Where(i => i.State == MatchState.Open)],
        };
    }
}
