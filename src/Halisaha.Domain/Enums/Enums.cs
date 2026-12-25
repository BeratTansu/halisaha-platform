namespace Halisaha.Domain.Enums;

public enum Position { Goalkeeper = 1, Defender = 2, Midfielder = 3, Forward = 4 }

public enum MatchType { Mixed = 1, WithOpponent = 2 }

public enum MatchStatus { Open = 1, Completed = 2, Cancelled = 3 }

/// <summary>
/// What a user sees about a match at a given moment. Not stored: computed from <see cref="MatchStatus"/>, the start time,
/// the free spots and the current time (see <c>MatchStates.Of</c>). A stored copy would go stale the minute a match starts.
/// </summary>
public enum MatchState { Open = 1, Full = 2, Started = 3, WithoutResult = 4, Completed = 5, Cancelled = 6 }

public enum RequestType { Application = 1, Invitation = 2 }

/// <summary>
/// Where a request was sent from (Dilim 20, decision 20-7): <c>Suggestion</c> from a recommendation ("Sana uygun" or the ranked
/// teammates under "Davet et"), <c>Search</c> from the search list. <c>null</c> on the request = anywhere else (a shared link, an
/// invitation by code) or older than this field. Kept only to measure whether recommendations are used; never shown.
/// Dilim 27: <c>Pool</c> an invitation from the "Müsait" tab; besides measuring (how many pool invitations are accepted) it carries
/// the pool limits (one in 24 hours per organizer, seven days after a rejection).
/// Dilim 35: <c>Weekly</c> "are you in this week?", sent by the app in the organizer's name when the next weekly match opens. It holds the
/// player's spot for a while and its acceptance is not announced to the organizer. A client can never send it.
/// </summary>
public enum RequestSource { Search = 1, Suggestion = 2, Pool = 3, Weekly = 4 }

/// <summary>
/// <c>Removed</c> (Dilim 16): kabul edilmiş istek, organizatör oyuncuyu kadrodan çıkarınca. Bu çiftte yeni başvuruyu kapatır;
/// organizatör yine davet edebilir (karar D2).
/// </summary>
public enum RequestStatus { Pending = 1, Accepted = 2, Rejected = 3, Withdrawn = 4, Removed = 5 }

/// <summary>
/// What happened, from the recipient's side (Dilim 21, 21-3 B). Stored as a number: never renumber, only append.
/// Player gets: ApplicationAccepted/Rejected, InvitationReceived, RemovedFromRoster, MatchCancelled.
/// Organizer gets: ApplicationReceived, InvitationAccepted/Rejected, PlayerLeft.
/// Dilim 22: MvpAwarded goes to a member chosen as the player of the match; it has no actor (the vote decided, nobody did it).
/// </summary>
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

    // Dilim 26: arkadaşlık olayları. Maça bağlı değiller (MatchId boş); aktör hep var.
    FriendRequestReceived = 11,
    FriendRequestAccepted = 12,
    FriendLinkJoined = 13,

    // Dilim 30: skor, gol ve asist. Oyuncuya "golünü ve asistini yaz" (geldi işaretlenince), organizatöre "onay bekleyen var",
    // beyanı değiştirilerek onaylanan oyuncuya haber.
    StatsRequested = 14,
    StatsAwaitingApproval = 15,
    StatsCorrected = 16,

    // Dilim 35: haftalık maç ve hatırlatma. "Bu hafta var mısın?" ve cevapsız kalana hatırlatması organizatörün adıyla; ötekilerin aktörü yok.
    WeeklyCall = 17,
    WeeklyOpened = 18,
    WeeklyStopped = 19,
    MatchReminder = 20,
    WeeklyCallReminder = 21,
    WeeklyDeclined = 22,

    // Dilim 36: önerdiğin saha eklendi. Maça bağlı değil, aktörü yok (yöneticinin adı söylenmez).
    VenueSuggestionApproved = 23,

    // Dilim 38: organizatör saati, sahayı ya da ücreti değiştirdi.
    MatchChanged = 24,

    // Karar 42: takım olayları; maça bağlı değiller, takımları var (Notification.SquadId).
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

    // Karar 42: takım maçı. "Var mısın?", kadro açıklanınca iki cevap, yöneticilere "kadroyu seç", maçı devralana haber.
    SquadMatchCall = 35,
    SquadRosterChosen = 36,
    SquadRosterNotChosen = 37,
    SquadRosterReminder = 38,
    MatchHandedOver = 39,

    // Karar 42, Paket 2: rakip teklifi. Takım olayları (maçı yok): yöneticilere "teklif geldi", gönderene "olmadı" ve "başkasıyla anlaştılar".
    SquadOfferReceived = 40,
    SquadOfferRejected = 41,
    SquadOfferClosed = 42,

    // Karar 42, Paket 2: bağlı maç. Hepsi alıcının kendi takımının maçına bağlı.
    OpponentFound = 43,
    OpponentLost = 44,
    VenueBooked = 45,
    VenueBookingReminder = 46,
    MatchChangeProposed = 47,
    MatchChangeRejected = 48,
    ScoreProposed = 49,
    ScoreAgreed = 50,

    // Karar 42, Paket 3: takıma başvuru. Takım olayları; ret kimin reddettiğini söylemez.
    SquadApplicationReceived = 51,
    SquadApplicationAccepted = 52,
    SquadApplicationRejected = 53,
}

/// <summary>Rakip teklifinin durumu (Karar 42). "Süresi doldu" saklanmaz, hesaplanır. Sayı olarak saklanır: yalnızca sona eklenir.</summary>
public enum SquadOfferStatus { Pending = 1, Accepted = 2, Rejected = 3, Withdrawn = 4, Countered = 5, Closed = 6 }

/// <summary>Takımdaki rol (Karar 42). Sayının sırası yetkinin sırasıdır: kaptan önce. Sayı olarak saklanır: yalnızca sona eklenir.</summary>
public enum SquadRole { Captain = 1, Deputy = 2, Player = 3 }

/// <summary>Takım davetinin saklanan durumu; kabul edilen satır silinir. Sayı olarak saklanır.</summary>
public enum SquadInvitationStatus { Pending = 1, Rejected = 2 }

/// <summary>Takıma başvurunun saklanan durumu; kabul edilen satır silinir. Sayı olarak saklanır.</summary>
public enum SquadApplicationStatus { Pending = 1, Rejected = 2 }

/// <summary>
/// Maçın havası (Karar 42), isteğe bağlı: Keyfine, Dengeli, Rekabetçi. Aramada süzer; öneriyi ve dengelemeyi etkilemez. Sayı olarak
/// saklanır: yeniden numaralanmaz, yalnızca sona eklenir.
/// </summary>
public enum Tempo { Casual = 1, Balanced = 2, Competitive = 3 }

/// <summary>Sahanın üstü (Dilim 36c). <c>Both</c>: işletmede ikisi de var. Bilinmiyorsa boş. Sayı olarak saklanır: yalnızca sona eklenir.</summary>
public enum VenueCover { Open = 1, Covered = 2, Both = 3 }

/// <summary>Saha önerisinin durumu (Dilim 36c). Sayı olarak saklanır: yalnızca sona eklenir.</summary>
public enum VenueSuggestionStatus { Pending = 1, Approved = 2, AlreadyListed = 3, NotVerified = 4 }

/// <summary>Yöneticinin yaptığı iş (Dilim 36b, işlem kaydı). Sayı olarak saklanır: yeniden numaralanmaz, yalnızca sona eklenir.</summary>
public enum AdminActionType
{
    VenueCreated = 1,
    VenueUpdated = 2,
    VenueClosed = 3,
    VenueReopened = 4,
    MemberSuspended = 5,
    SuspensionLifted = 6,
    ReportReviewed = 7,
    SuggestionApproved = 8,
    SuggestionDeclined = 9,

    // Karar 42: bildirilen takım.
    SquadNameReset = 10,
    SquadClosed = 11,
    SquadReportDismissed = 12,
}

/// <summary>Bir arkadaşlığın nasıl kurulduğu (Dilim 26): kodla gönderilen istek kabul edildi ya da davet bağlantısı. Sayı olarak saklanır.</summary>
public enum FriendshipSource { Code = 1, Link = 2 }

/// <summary>
/// Arkadaşlık isteğinin saklanan durumu (Dilim 26). Kabul edilen ve geri çekilen istek satırı silinir (arkadaşlık kendisi kayıttır);
/// süresi dolan istek <c>Pending</c> kalır, "doldu" hesaplanır (<c>FriendRequest.IsExpiredAt</c>). Sayı olarak saklanır.
/// </summary>
public enum FriendRequestStatus { Pending = 1, Rejected = 2 }

/// <summary>Bildirme sebebi (Dilim 26, A8). Sayı olarak saklanır: yeniden numaralanmaz, yalnızca sona eklenir.</summary>
public enum ReportReason { Harassment = 1, FakeAccount = 2, NoShow = 3, Other = 4 }

public enum Team { A = 1, B = 2 }

/// <summary>
/// Where a completed match's played lineup came from (Dilim 22, N22-1). <c>Plan</c>: the lineup on the pitch when the organizer
/// completed the match (arranged by hand or by the rule). <c>OrganizerConfirmed</c>: the organizer looked at it afterwards and
/// said "we played like this", or corrected it. Stored as a number: never renumber.
/// </summary>
public enum PlayedLineupSource { Plan = 1, OrganizerConfirmed = 2 }

/// <summary>Maçın bir takım için sonucu (Dilim 30). Hesaplanır, saklanmaz.</summary>
public enum MatchOutcome { Won = 1, Drawn = 2, Lost = 3 }

public enum StatKind { Goals = 1, Assists = 2 }

/// <summary>Hazır avatarın forma rengi (Dilim 29). Sayı olarak saklanır: yeniden numaralanmaz, yalnızca sona eklenir.</summary>
public enum JerseyColor
{
    Red = 1, Orange = 2, Yellow = 3, Green = 4, Turquoise = 5, Blue = 6, Purple = 7, Pink = 8, White = 9, Black = 10,
}

public enum Attendance { NotRecorded = 0, Present = 1, Absent = 2 }

/// <summary>
/// How the signed-in user stands to a match (Dilim 13). Computed from stored facts, never stored. Precedence is fixed in
/// <c>ViewerActions.RelationOf</c>: the organizer is also on the roster, so Organizer wins over Participant.
/// </summary>
public enum ViewerRelation { None = 0, Organizer = 1, Participant = 2, Invited = 3, Applicant = 4, Rejected = 5, Removed = 6 }

/// <summary>
/// What the signed-in user may do on the match page right now (Dilim 13). The client draws one button per action.
/// <c>Manage</c> and <c>Rate</c> (Dilim 14) open another page (the organizer's screen, the rating sheet) instead of sending a command.
/// </summary>
public enum ViewerAction { Apply = 1, Withdraw = 2, Leave = 3, AcceptInvitation = 4, DeclineInvitation = 5, Manage = 6, Rate = 7 }

/// <summary>
/// Which side of the line a player prefers (Dilim 22, N22-2). <c>Any</c> = "fark etmez": existing profiles and goalkeepers.
/// Stored as a number: never renumber.
/// </summary>
public enum PlayingSide { Any = 0, Left = 1, Center = 2, Right = 3 }

/// <summary>
/// A player's attribute (Dilim 22, N22-3), on a 1–5 scale. Not stored on the profile: computed from the profile questions
/// (and, from Dilim 22 part 2, from teammates' ratings). <c>Goalkeeping</c> only for someone whose line or second line is goal.
/// Stored as a number in rating rows: never renumber.
/// </summary>
public enum PlayerAttribute { Pace = 1, Shooting = 2, Passing = 3, Technique = 4, Defending = 5, Goalkeeping = 6 }

/// <summary>
/// The profile questions (Dilim 22, N22-5): one concrete question per attribute (same numbers as <see cref="PlayerAttribute"/>)
/// and two about experience. The raw answer (1..n) is what is stored; attributes and the level are computed from it.
/// Stored as a number: never renumber, only append.
/// </summary>
public enum AssessmentQuestion
{
    Pace = 1,
    Shooting = 2,
    Passing = 3,
    Technique = 4,
    Defending = 5,
    Goalkeeping = 6,
    Frequency = 7,
    TeamHistory = 8,
}

/// <summary>
/// Days of the week a player is available (Dilim 27, D1). A bit per day; the form only offers the next seven days, so a day
/// name picks exactly one date (and the same day every week when it repeats). Stored as a number: never renumber.
/// </summary>
[Flags]
public enum Weekdays
{
    None = 0,
    Sunday = 1,
    Monday = 2,
    Tuesday = 4,
    Wednesday = 8,
    Thursday = 16,
    Friday = 32,
    Saturday = 64,
    All = 127,
}

/// <summary>
/// Parts of the day a player is available (Dilim 27, D1), in Turkish time: day 06–17, evening 17–21, night 21–06 (the night of
/// Thursday ends Friday 06:00). <c>Any</c> = "fark etmez". Stored as a number: never renumber.
/// </summary>
[Flags]
public enum AvailabilitySlots
{
    None = 0,
    Day = 1,
    Evening = 2,
    Night = 4,
    Any = 7,
}

/// <summary>Lines a player is available for (Dilim 27, D3). <c>Any</c> = "fark etmez". Stored as a number: never renumber.</summary>
[Flags]
public enum PositionSet
{
    None = 0,
    Goalkeeper = 1,
    Defender = 2,
    Midfielder = 4,
    Forward = 8,
    Any = 15,
}

/// <summary>
/// Who can find an available player in the pool (Dilim 27, D4): every organizer in his province, or only those he knows (friends
/// and people he played with). Stored as a number: never renumber.
/// </summary>
public enum AvailabilityVisibility { Everyone = 1, KnownOnly = 2 }
