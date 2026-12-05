using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// <c>{ players: [{ displayName, position, isOrganizer, isMe, phone }], externalPlayerCount }</c>. Herkes "Ad S."; Id, seviye,
/// e-posta yok. <c>phone</c> (Dilim 14, G2) çoğu zaman <c>null</c>: yalnızca isteyen kadrodaysa, sahibi "kadroma göster"i
/// açtıysa ve maç açık, başlangıcından 3 saat geçmemişse dolu. <c>isMe</c> yalnızca isteyenin kendi satırında doğru (Dilim 13): başkası hakkında bir şey söylemez. Dışarıdan gelenlerin yalnızca sayısı var: platform üyesi değiller, adları da yok.
/// <c>lineup</c> (Dilim 15): kadronun sahadaki hâli, <see cref="Lineups"/>'ın kuralıyla; yer, <c>players</c> listesindeki sırayı
/// (<c>player</c>) taşır, yeni kişisel veri yok. <c>playerId</c> (Dilim 16) yalnızca organizatöre dolu: düzeni kaydetmek ve kadrodan
/// çıkarmak için; diğerlerine <c>null</c>.
/// </summary>
public sealed record RosterResponse(IReadOnlyList<RosterPlayerResponse> Players, int ExternalPlayerCount, LineupResponse Lineup)
{
    public static RosterResponse From(MatchRosterResult roster) => new(
        [.. roster.Players.Select(p => new RosterPlayerResponse(p.DisplayName, p.Position, p.IsOrganizer, p.IsMe, p.Phone, p.PlayerId))],
        roster.ExternalPlayerCount,
        LineupResponse.From(roster.Lineup ?? throw new InvalidOperationException("The roster handler sets the lineup.")));
}

/// <summary>
/// <c>{ hasOpponent, isManual, formations, teams: [{ team, formation, slots: [{ line, player, external }] }] }</c>. Karma maçta iki
/// takım (A altta, B üstte); rakipli maçta yalnızca A ve <c>hasOpponent: true</c> (üst yarı rakibin). <c>slots</c> kaleden
/// forvete, her hatta soldan sağa (hattaki sırası = <c>order</c>); boş yer <c>player: null, external: false</c>.
/// <c>isManual</c> (Dilim 16): organizatör düzenledi. <c>formations</c>: bu takım büyüklüğünde seçilebilecek dizilişler.
/// </summary>
public sealed record LineupResponse(bool HasOpponent, bool IsManual, IReadOnlyList<string> Formations, IReadOnlyList<TeamLineupResponse> Teams)
{
    public static LineupResponse From(Lineup lineup) => new(
        lineup.HasOpponent,
        lineup.IsManual,
        [.. lineup.Formations.Select(f => f.ToString())],
        [.. lineup.Teams.Select(t => new TeamLineupResponse(
            t.Team,
            t.Formation.ToString(),
            [.. t.Slots.Select(s => new LineupSlotResponse(s.Line, s.PlayerIndex, s.IsExternal))]))]);
}

public sealed record TeamLineupResponse(Team Team, string Formation, IReadOnlyList<LineupSlotResponse> Slots);

public sealed record LineupSlotResponse(Position Line, int? Player, bool External);

public sealed record RosterPlayerResponse(string DisplayName, Position Position, bool IsOrganizer, bool IsMe, string? Phone, Guid? PlayerId)
{
    // Kişisel veri ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Position = {Position}, IsOrganizer = {IsOrganizer}, IsMe = {IsMe}, HasPhone = {Phone is not null}");
        return true;
    }
}
