using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// <c>{ players: [{ displayName, position, isOrganizer, isMe, phone }], externalPlayerCount }</c>. Herkes "Ad S."; Id, seviye,
/// e-posta yok. <c>phone</c> (Dilim 14, G2) çoğu zaman <c>null</c>: yalnızca isteyen kadrodaysa, sahibi "kadroma göster"i
/// açtıysa ve maç açık, başlangıcından 3 saat geçmemişse dolu. <c>isMe</c> yalnızca isteyenin kendi satırında doğru (Dilim 13): başkası hakkında bir şey söylemez. Dışarıdan gelenlerin yalnızca sayısı var: platform üyesi değiller, adları da yok.
/// </summary>
public sealed record RosterResponse(IReadOnlyList<RosterPlayerResponse> Players, int ExternalPlayerCount)
{
    public static RosterResponse From(MatchRosterResult roster) => new(
        [.. roster.Players.Select(p => new RosterPlayerResponse(p.DisplayName, p.Position, p.IsOrganizer, p.IsMe, p.Phone))],
        roster.ExternalPlayerCount);
}

public sealed record RosterPlayerResponse(string DisplayName, Position Position, bool IsOrganizer, bool IsMe, string? Phone)
{
    // Kişisel veri ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Position = {Position}, IsOrganizer = {IsOrganizer}, IsMe = {IsMe}, HasPhone = {Phone is not null}");
        return true;
    }
}
