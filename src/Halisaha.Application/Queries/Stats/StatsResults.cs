using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Queries.Stats;

/// <summary>Kadrodaki bir oyuncunun bu maçtaki kaydı, sorgudan geldiği hâliyle.</summary>
public sealed record MatchStatsPlayerRow(
    Guid PlayerId, string DisplayName, Attendance Attendance, Team? Team, int? DeclaredGoals, int? DeclaredAssists, int? ApprovedGoals, int? ApprovedAssists)
{
    public JerseySummary? Jersey { get; init; }

    public StatLine? Declared => DeclaredGoals is { } g && DeclaredAssists is { } a ? new StatLine(g, a) : null;

    public StatLine? Approved => ApprovedGoals is { } g && ApprovedAssists is { } a ? new StatLine(g, a) : null;
}

public sealed record MatchStatsGuestRow(Guid GuestId, string? DisplayName, Team? Team, int? Goals, int? Assists)
{
    public StatLine? Stats => Goals is { } g && Assists is { } a ? new StatLine(g, a) : null;
}

public sealed record MatchStatsSnapshot(
    Guid OrganizerUserId, string OrganizerDisplayName, MatchType Type, MatchStatus Status, DateTimeOffset? CompletedAt, bool HasPlayedLineup,
    int? ScoreA, int? ScoreB, IReadOnlyList<MatchStatsPlayerRow> Players, IReadOnlyList<MatchStatsGuestRow> Guests)
{
    public MatchScore? Score => ScoreA is { } a && ScoreB is { } b ? new MatchScore(a, b) : null;
}

/// <summary>
/// Maç sayfasındaki satır: gol ya da asisti olan biri. <paramref name="IsPending"/>: "onay bekliyor", istatistiğe girmedi. Beyanı
/// düzeltilen oyuncunun ne yazdığı burada yok; onu yalnızca kendisi ve organizatör görür.
/// </summary>
public sealed record ScorerResult(string? DisplayName, bool IsGuest, bool IsMe, Team Team, StatLine Line, bool IsPending, JerseySummary? Jersey);

/// <summary>Benim kaydım: ne yazdım, ne onaylandı.</summary>
public sealed record MyMatchStats(StatLine? Declared, StatLine? Approved);

/// <summary>Organizatörün listesinde bir üye. <c>Declared</c> boşsa henüz yazmadı.</summary>
public sealed record ApprovalRow(Guid PlayerId, string DisplayName, bool IsMe, Team Team, StatLine? Declared, StatLine? Approved, JerseySummary? Jersey);

public sealed record GuestApprovalRow(Guid GuestId, string? DisplayName, Team Team, StatLine? Line);

public sealed record ApprovalSheet(DateTimeOffset OpenUntil, bool IsOpen, IReadOnlyList<ApprovalRow> Players, IReadOnlyList<GuestApprovalRow> Guests);

/// <param name="DeclarableUntil">Ben yazabiliyorsam (kadrodayım, "geldi", onaylanmadı, süre dolmadı) son an; değilse <c>null</c>.</param>
/// <param name="Approvals">Yalnızca organizatöre.</param>
public sealed record MatchStatsResult(
    MatchType Type, MatchScore? Score, string OrganizerDisplayName, IReadOnlyList<ScorerResult> Scorers, MyMatchStats? Mine,
    DateTimeOffset? DeclarableUntil, ApprovalSheet? Approvals);

/// <summary>Bir oyuncunun toplamları. Galibiyet, beraberlik, mağlubiyet yalnızca skoru girilmiş maçlardan.</summary>
public sealed record PlayerTotals(int Matches, int Goals, int Assists, int Mvps, int Won, int Drawn, int Lost);

public sealed record PlayedMatchRow(
    Guid MatchId, DateTimeOffset StartsAt, string VenueName, MatchType Type, Team? Team, int? ScoreA, int? ScoreB,
    int? DeclaredGoals, int? DeclaredAssists, int? ApprovedGoals, int? ApprovedAssists, bool IsMvp);

public sealed record RankedPlayerRow(Guid UserId, string DisplayName, int Matches, int Goals, int Assists)
{
    public JerseySummary? Jersey { get; init; }
}
