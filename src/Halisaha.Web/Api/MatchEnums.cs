namespace Halisaha.Web.Api;

// API'nin enum'larının istemci kopyası (Web, API projelerine referans vermez; sözleşme JSON). Değerler metin olarak
// gelir ("Mixed"), sayı kabul edilmez: adlar API'deki adlarla aynı kalmalı.

public enum MatchType { Mixed = 1, WithOpponent = 2 }

public enum MatchState { Open = 1, Full = 2, Started = 3, WithoutResult = 4, Completed = 5, Cancelled = 6 }

/// <summary>İsteyenin maçla ilişkisi (Dilim 13). Aramada rozet, detayda düğmelerin başlığı.</summary>
public enum ViewerRelation { None = 0, Organizer = 1, Participant = 2, Invited = 3, Applicant = 4, Rejected = 5, Removed = 6 }

/// <summary>Detayda çizilecek düğmeler: listeyi sunucu verir, istemci kural bilmez.</summary>
// Manage ve Rate (Dilim 14) komut değil, başka bir sayfaya giriş: MatchPage onları düğme olarak basmaz (bağlantıları ayrı).
public enum ViewerAction { Apply = 1, Withdraw = 2, Leave = 3, AcceptInvitation = 4, DeclineInvitation = 5, Manage = 6, Rate = 7 }

/// <summary>Sahadaki takım (Dilim 15): A alt yarı, B üst yarı.</summary>
public enum Team { A = 1, B = 2 }

/// <summary>
/// Oynanan kadronun kaynağı (Dilim 22, N22-1): tamamlanırken ekrandaki plan, ya da organizatörün "böyle oynadık"ı / düzeltmesi.
/// </summary>
public enum PlayedLineupSource { Plan = 1, OrganizerConfirmed = 2 }

// Bekleyen isteğin türü (Dilim 14, Yönet ekranı): başvuru oyuncudan, davet organizatörden.
public enum RequestType { Application = 1, Invitation = 2 }

/// <summary>
/// Öneri gerekçesi (Dilim 20). Sunucu en fazla iki tane, önem sırasıyla verir; istemci yalnızca metne çevirir.
/// </summary>
public enum FitReason
{
    GoalkeeperNeeded = 1,
    SimilarLevel = 2,
    SameDistrict = 3,
    KnowsSomeone = 4,
    UsualTime = 5,
    AlmostFull = 6,
    SameProvince = 7,
    DefenderNeeded = 8,
    MidfielderNeeded = 9,
    ForwardNeeded = 10,
    Available = 11,
}

/// <summary>Başvurunun ya da davetin nereden gönderildiği (Dilim 20, karar 20-7). Yalnızca ölçüm; ekranda görünmez.</summary>
public enum RequestSource { Search = 1, Suggestion = 2, Pool = 3 }
