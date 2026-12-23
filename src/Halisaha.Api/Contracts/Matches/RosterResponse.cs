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
/// <remarks>
/// Dilim 17: <c>guests: [{ id, displayName, position }]</c>, maçtaki sırasıyla. <c>displayName</c> organizatörün verdiği kısa ad
/// ("Eren E.") ya da <c>null</c> (kadroda "+1"); <c>position</c> bilinmiyorsa <c>null</c>. Sahadaki +1 yerleri <c>guest</c> ile bu
/// listedeki sırayı taşır. <c>externalPlayerCount</c> = listenin uzunluğu (eski istemciler için).
/// Dilim 22: <c>playedLineup</c> <c>"Plan"</c> ya da <c>"OrganizerConfirmed"</c>: maç tamamlanmış ve <c>lineup</c> oynanan kadro;
/// <c>null</c>: maç bitmemiş (lineup plan) ya da Dilim 22'den önce bitmiş.
/// </remarks>
public sealed record RosterResponse(
    IReadOnlyList<RosterPlayerResponse> Players, int ExternalPlayerCount, LineupResponse Lineup, IReadOnlyList<RosterGuestResponse> Guests,
    PlayedLineupSource? PlayedLineup)
{
    public static RosterResponse From(MatchRosterResult roster) => new(
        [.. roster.Players.Select(p => new RosterPlayerResponse(p.DisplayName, p.Position, p.IsOrganizer, p.IsMe, p.Phone, p.PlayerId)
        {
            Record = p.Record is { } r ? new RosterRecordResponse(r.Matches, r.Mvps) : null,
            ParticipationId = p.ParticipationId,
            FriendId = p.FriendId,
            FriendRequestSent = p.FriendRequestSent,
            Jersey = Me.JerseyResponse.From(p.Jersey),
        })],
        roster.ExternalPlayerCount,
        LineupResponse.From(roster.Lineup ?? throw new InvalidOperationException("The roster handler sets the lineup.")),
        [.. roster.GuestList.Select(g => new RosterGuestResponse(g.Id, g.DisplayName, g.Position))],
        roster.PlayedLineup);
}

/// <summary>Kadrodaki +1 (Dilim 17). Kişisel veri olarak yalnızca organizatörün yazdığı kısa ad.</summary>
public sealed record RosterGuestResponse(Guid Id, string? DisplayName, Position? Position);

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
            [.. t.Slots.Select(s => new LineupSlotResponse(s.Line, s.PlayerIndex, s.IsExternal, s.GuestIndex))]))]);
}

public sealed record TeamLineupResponse(Team Team, string Formation, IReadOnlyList<LineupSlotResponse> Slots);

/// <summary>Bir yer. <c>guest</c> (Dilim 17): +1'in <c>guests</c> listesindeki sırası; <c>external: true</c> ile birlikte.</summary>
public sealed record LineupSlotResponse(Position Line, int? Player, bool External, int? Guest);

/// <summary>Dilim 22: <c>record: { matches, mvps }</c> yalnızca kişi kadroda göstermeyi seçtiyse; değilse alan yok.</summary>
public sealed record RosterRecordResponse(int Matches, int Mvps);

public sealed record RosterPlayerResponse(string DisplayName, Position Position, bool IsOrganizer, bool IsMe, string? Phone, Guid? PlayerId)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RosterRecordResponse? Record { get; init; }

    /// <summary>
    /// Dilim 26 Parti 2 (kadro kartı): yalnızca sen de kadrodaysan ve satır senin değilse. Kart bununla açılır; istek ve bildir bu katılım
    /// üzerinden (<c>/api/matches/{matchId}/participants/{participationId}/…</c>).
    /// </summary>
    public Guid? ParticipationId { get; init; }

    /// <summary>Kart: arkadaşınsa Id'si ("Profilini gör" → <c>/friends/{id}</c>).</summary>
    public Guid? FriendId { get; init; }

    /// <summary>Kart: bu kişiye bekleyen isteğin var.</summary>
    public bool FriendRequestSent { get; init; }

    /// <summary>Dilim 29: <c>{ color, number }</c>; seçilmediyse <c>null</c>.</summary>
    public Me.JerseyResponse? Jersey { get; init; }

    // Kişisel veri ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Position = {Position}, IsOrganizer = {IsOrganizer}, IsMe = {IsMe}, HasPhone = {Phone is not null}");
        return true;
    }
}
