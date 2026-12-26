using System.Net.Http.Json;

namespace Halisaha.Web.Api;

/// <summary>Sunucunun <c>NotificationType</c>'ı (Dilim 21). Metin olarak gelir; Türkçe cümle <see cref="Matches.NotificationText"/>'te.</summary>
public enum NotificationType
{
    ApplicationReceived = 1,
    ApplicationAccepted = 2,
    ApplicationRejected = 3,
    InvitationReceived = 4,
    InvitationAccepted = 5,
    InvitationRejected = 6,
    RemovedFromRoster = 7,
    PlayerLeft = 8,
    MatchCancelled = 9,
    MvpAwarded = 10,
    FriendRequestReceived = 11,
    FriendRequestAccepted = 12,
    FriendLinkJoined = 13,
    StatsRequested = 14,
    StatsAwaitingApproval = 15,
    StatsCorrected = 16,
    WeeklyCall = 17,
    WeeklyOpened = 18,
    WeeklyStopped = 19,
    MatchReminder = 20,
    WeeklyCallReminder = 21,
    WeeklyDeclined = 22,
    VenueSuggestionApproved = 23,
    MatchChanged = 24,
    SquadInvitationReceived = 25,
    SquadInvitationAccepted = 26,
    SquadMemberJoined = 27,
    SquadMemberLeft = 28,
    SquadMemberRemoved = 29,
    SquadCaptaincyReceived = 30,
    SquadDeputyChosen = 31,
    SquadClosed = 32,
    SquadClosedByAdmin = 33,
    SquadNameReset = 34,
    SquadMatchCall = 35,
    SquadRosterChosen = 36,
    SquadRosterNotChosen = 37,
    SquadRosterReminder = 38,
    MatchHandedOver = 39,
    SquadOfferReceived = 40,
    SquadOfferRejected = 41,
    SquadOfferClosed = 42,
    OpponentFound = 43,
    OpponentLost = 44,
    VenueBooked = 45,
    VenueBookingReminder = 46,
    MatchChangeProposed = 47,
    MatchChangeRejected = 48,
    ScoreProposed = 49,
    ScoreAgreed = 50,
    SquadApplicationReceived = 51,
    SquadApplicationAccepted = 52,
    SquadApplicationRejected = 53,
}

/// <summary>
/// Bir bildirim: ne oldu, hangi maç, kim ("Ad S."), maç ne zaman ve nerede, okundu mu. Dilim 26: arkadaşlık olaylarında maç alanları
/// boş, <c>ActorId</c> dolu (arkadaşın profili).
/// </summary>
public sealed record Notification(
    Guid Id, NotificationType Type, Guid? MatchId, string? ActorName, DateTimeOffset? MatchStartsAt, string? VenueName,
    DateTimeOffset CreatedAt, bool IsRead, Guid? ActorId = null, Guid? SquadId = null, string? SquadName = null);

public sealed class NotificationClient(HttpClient http)
{
    /// <summary><c>GET /api/me/notifications</c>: son 30 gün, en yeni üstte, en fazla 50.</summary>
    public Task<ApiResult<List<Notification>>> ListAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<Notification>>(ct => http.GetAsync("api/me/notifications", ct), cancellationToken);

    /// <summary>
    /// Okunmamış bildirim ve (Dilim 26) bana gelen açık arkadaşlık isteği sayısı; API'ye ulaşılamaz ya da reddederse null (rozetler
    /// sessizce eskisini korur).
    /// </summary>
    public async Task<UnreadCount?> UnreadCountAsync(CancellationToken cancellationToken = default)
    {
        var result = await ApiCall.ReadAsync<UnreadCount>(ct => http.GetAsync("api/me/notifications/unread-count", ct), cancellationToken);
        return result.Value;
    }

    /// <summary><c>POST /api/me/notifications/read</c>: <paramref name="upTo"/> ve öncesi okundu (21-5 A).</summary>
    public Task<ApiResult> MarkReadAsync(DateTimeOffset upTo, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync("api/me/notifications/read", new { upTo }, ApiJson.Options, ct), cancellationToken);

    public sealed record UnreadCount(int Count, int FriendRequests = 0, int Messages = 0);
}
