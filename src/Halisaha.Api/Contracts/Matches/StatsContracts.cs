using Halisaha.Api.Contracts.Me;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Commands.Stats;
using Halisaha.Application.Queries.Stats;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Contracts.Matches;

/// <summary><c>{ scoreA, scoreB }</c> (Dilim 30): karma maçta A ve B takımı, rakipli maçta biz ve rakip.</summary>
public sealed record ScoreRequest(int? ScoreA, int? ScoreB)
{
    public EnterScoreCommand ToCommand(Guid actorId, Guid matchId) => new(actorId, matchId, new ScoreInput(ScoreA, ScoreB));

    /// <summary>Tamamlarken: iki alan da boşsa skor girilmedi.</summary>
    public CompleteMatchCommand ToCompleteCommand(Guid actorId, Guid matchId) =>
        new(actorId, matchId, ScoreA is null && ScoreB is null ? null : new ScoreInput(ScoreA, ScoreB));
}

/// <summary><c>{ goals, assists }</c>: kendi golün ve asistin.</summary>
public sealed record DeclareStatsRequest(int? Goals, int? Assists)
{
    public DeclareStatsCommand ToCommand(Guid actorId, Guid matchId) => new(actorId, matchId, new StatInput(Goals, Assists));
}

/// <summary>
/// <c>{ players: [{ playerId, declaredGoals, declaredAssists, goals, assists }], guests: [{ guestId, goals, assists }] }</c>.
/// <c>declared…</c> ekranda gördüğün beyan; oyuncu bu sırada değiştirdiyse 409 <c>stats.declaration_changed</c>.
/// </summary>
public sealed record ApproveStatsRequest(IReadOnlyList<PlayerApprovalRequest>? Players, IReadOnlyList<GuestStatsRequest>? Guests)
{
    public ApproveStatsCommand ToCommand(Guid actorId, Guid matchId) => new(
        actorId, matchId,
        [.. (Players ?? []).Select(p => new ApprovalInput(p.PlayerId, new StatInput(p.DeclaredGoals, p.DeclaredAssists), new StatInput(p.Goals, p.Assists)))],
        [.. (Guests ?? []).Select(g => new GuestStatInput(g.GuestId, new StatInput(g.Goals, g.Assists)))]);
}

public sealed record PlayerApprovalRequest(Guid PlayerId, int? DeclaredGoals, int? DeclaredAssists, int? Goals, int? Assists);

public sealed record GuestStatsRequest(Guid GuestId, int? Goals, int? Assists);

/// <summary><c>{ goals, assists }</c>.</summary>
public sealed record StatLineResponse(int Goals, int Assists)
{
    public static StatLineResponse? From(StatLine? line) => line is { } l ? new(l.Goals, l.Assists) : null;
}

public sealed record ScoreResponse(int A, int B)
{
    public static ScoreResponse? From(MatchScore? score) => score is { } s ? new(s.A, s.B) : null;
}

/// <summary>
/// <c>GET /api/matches/{id}/stats</c>: <c>{ type, score: { a, b } | null, organizerName, scorers: [...], mine, declarableUntil,
/// approvals }</c>. <c>scorers</c> herkese aynı; <c>pending: true</c> "onay bekliyor" (istatistikte yok). <c>mine</c> kendi beyanın ve
/// onaylanan değerin; <c>declarableUntil</c> doluysa yazabilirsin. <c>approvals</c> yalnızca organizatöre.
/// </summary>
public sealed record MatchStatsResponse(
    MatchType Type, ScoreResponse? Score, string OrganizerName, IReadOnlyList<ScorerResponse> Scorers, MyMatchStatsResponse? Mine,
    DateTimeOffset? DeclarableUntil, ApprovalsResponse? Approvals)
{
    public static MatchStatsResponse From(MatchStatsResult r) => new(
        r.Type,
        ScoreResponse.From(r.Score),
        r.OrganizerDisplayName,
        [.. r.Scorers.Select(s => new ScorerResponse(
            s.DisplayName, s.IsGuest, s.IsMe, s.Team, s.Line.Goals, s.Line.Assists, s.IsPending, JerseyResponse.From(s.Jersey)))],
        r.Mine is { } mine ? new MyMatchStatsResponse(StatLineResponse.From(mine.Declared), StatLineResponse.From(mine.Approved)) : null,
        r.DeclarableUntil,
        r.Approvals is not { } sheet
            ? null
            : new ApprovalsResponse(
                sheet.OpenUntil, sheet.IsOpen,
                [.. sheet.Players.Select(p => new ApprovalRowResponse(
                    p.PlayerId, p.DisplayName, p.IsMe, p.Team, StatLineResponse.From(p.Declared), StatLineResponse.From(p.Approved),
                    JerseyResponse.From(p.Jersey)))],
                [.. sheet.Guests.Select(g => new GuestApprovalResponse(g.GuestId, g.DisplayName, g.Team, StatLineResponse.From(g.Line)))]));
}

public sealed record ScorerResponse(
    string? DisplayName, bool IsGuest, bool IsMe, Team Team, int Goals, int Assists, bool Pending, JerseyResponse? Jersey);

public sealed record MyMatchStatsResponse(StatLineResponse? Declared, StatLineResponse? Approved);

public sealed record ApprovalsResponse(
    DateTimeOffset OpenUntil, bool IsOpen, IReadOnlyList<ApprovalRowResponse> Players, IReadOnlyList<GuestApprovalResponse> Guests);

public sealed record ApprovalRowResponse(
    Guid PlayerId, string DisplayName, bool IsMe, Team Team, StatLineResponse? Declared, StatLineResponse? Approved, JerseyResponse? Jersey);

public sealed record GuestApprovalResponse(Guid GuestId, string? DisplayName, Team Team, StatLineResponse? Line);
