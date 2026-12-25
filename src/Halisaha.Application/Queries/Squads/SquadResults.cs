using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Queries.Squads;

/// <summary>Takım her yerde aynı üçlüyle görünür: Id, ad, renk (kartta, maç sayfasında, davette).</summary>
public sealed record SquadBadge(Guid Id, string Name, JerseyColor Color);

/// <summary>Takım sekmesindeki kart. <c>UnansweredMatches</c>: "var mısın?" sorusuna cevap vermediğim yaklaşan maçlar.</summary>
public sealed record MySquadResult(
    Guid Id, string Name, JerseyColor Color, string DistrictName, Tempo? Tempo, SquadRole MyRole, int MemberCount, int UnansweredMatches);

/// <summary>Bana gelen açık takım daveti; davet edenin adı "Ad S.".</summary>
public sealed record MySquadInvitationResult(
    Guid Id, SquadBadge Squad, string DistrictName, Tempo? Tempo, int MemberCount, string InvitedBy, DateTimeOffset ExpiresAt);

/// <param name="PlayerId">
/// Yalnızca yöneticilere (kadro seçme, yardımcı, çıkarma onunla): ötekilere veritabanından çıkmaz (kadrodaki kural, Dilim 16).
/// </param>
public sealed record SquadMemberResult(
    Guid? PlayerId, string DisplayName, Position Position, JerseySummary? Jersey, SquadRole Role, bool IsMe, bool IsActive);

public sealed record SquadPendingInvitationResult(Guid Id, string DisplayName, DateTimeOffset ExpiresAt);

/// <param name="MyAnswer">"Var mısın?" cevabım; vermediysem <c>null</c>.</param>
/// <param name="Coming">Kaç üye "varım" dedi. Kimin dediğini yalnızca yönetici, kadro seçerken görür.</param>
public sealed record SquadMatchResult(
    Guid MatchId, MatchType Type, DateTimeOffset StartsAt, int Capacity, int RosterCount, string VenueName, string DistrictName,
    bool? MyAnswer, bool OnRoster, bool IsOrganizer, bool IsAnnounced, int Coming, int Waiting)
{
    /// <summary>Platformdaki rakip; yoksa <c>null</c>.</summary>
    public SquadBadge? Opponent { get; init; }

    public bool SeeksOpponent { get; init; }
}

/// <summary>Takım sayfası; yalnızca üyesine.</summary>
public sealed record SquadDetailResult(
    Guid Id, string Name, JerseyColor Color, int DistrictId, string DistrictName, int ProvinceId, Tempo? Tempo, SquadRole MyRole, int PlayedMatches,
    IReadOnlyList<SquadMemberResult> Members, IReadOnlyList<SquadMatchResult> Upcoming, IReadOnlyList<SquadPendingInvitationResult> Invitations)
{
    /// <summary>Paket 2: karne ve en yeniden eskiye son 5 onaylı sonuç; saklanmaz.</summary>
    public Opponents.SquadRecord Record { get; init; } = new(0, 0, 0, 0);

    public IReadOnlyList<SquadLastResult> LastResults { get; init; } = [];

    /// <summary>Cevap bekleyen rakip teklifi; yalnızca yöneticilere.</summary>
    public int OffersToAnswer { get; init; }

    /// <summary>Paket 3: cevap bekleyen başvuru; yalnızca yöneticilere.</summary>
    public int ApplicationsToAnswer { get; init; }

    /// <summary>"Topçu arıyoruz" ilanı açık mı.</summary>
    public bool SeeksPlayers { get; init; }
}

public sealed record SquadLastResult(Guid MatchId, SquadBadge Opponent, int Us, int Them, DateTimeOffset StartsAt);

/// <summary>Yöneticiye takımın bağlantısı: paylaşılacak belirteç, ne zamana kadar, kaç kişi katıldı.</summary>
public sealed record SquadLinkResult(string Token, DateTimeOffset ExpiresAt, int JoinedCount);

/// <summary>Bağlantı satırının okunan hâli.</summary>
public sealed record SquadLinkRow(
    Guid SquadId, string Name, JerseyColor Color, string DistrictName, Tempo? Tempo, int MemberCount, string CaptainName, DateTimeOffset ExpiresAt,
    bool IsUsable, bool ViewerIsMember, bool ViewerIsBlocked);

/// <summary>
/// Bağlantı sayfasında görünen (girişsiz de): takım, kaptan "Ad S.", kaç kişi. Üyelerin adı yok. <c>IsMember</c>: açan zaten takımda.
/// </summary>
public sealed record SquadLinkPreviewResult(
    Guid SquadId, string Name, JerseyColor Color, string DistrictName, Tempo? Tempo, int MemberCount, string CaptainName, DateTimeOffset ExpiresAt,
    bool IsMember);

/// <param name="Answer"><c>true</c> varım, <c>false</c> yokum, <c>null</c> cevap yok.</param>
/// <param name="WasInLastRoster">"Geçen maçın kadrosu" tek dokunuşu için.</param>
public sealed record SquadCandidateResult(
    Guid PlayerId, string DisplayName, Position Position, JerseySummary? Jersey, bool? Answer, bool OnRoster, bool IsOrganizer, bool WasInLastRoster,
    SquadRole Role);

/// <summary>Kadro seçme ekranı; yalnızca yöneticilere. <c>Outsiders</c>: ilandan ya da davetle gelen, takımda olmayanlar; yer tutarlar.</summary>
public sealed record SquadRosterResult(
    Guid MatchId, SquadBadge Squad, DateTimeOffset StartsAt, string VenueName, int Capacity, int GuestCount, bool IsOpen, bool IsListed,
    DateTimeOffset? AnnouncedAt, IReadOnlyList<string> Outsiders, IReadOnlyList<SquadCandidateResult> Players);

/// <summary>Maç sayfasındaki takım bölümü. Üye olmayana yalnızca takım ve ilan durumu; sayılar ve cevap boş.</summary>
public sealed record MatchSquadResult(
    Guid Id, string Name, JerseyColor Color, bool IsAnnounced, bool IsListed, bool IsMember, bool CanManage, bool? MyAnswer, int? Coming, int? Waiting)
{
    /// <summary>Rakibin maçı (Paket 2); platformda rakip yoksa <c>null</c>. Ayrıntı <c>GET …/opponent</c>'te.</summary>
    public Guid? OpponentMatchId { get; init; }

    public bool SeeksOpponent { get; init; }
}

/// <summary>Site yöneticisine: adı bildirilmiş takım, açık bildirimleriyle.</summary>
public sealed record ReportedSquadResult(
    Guid SquadId, string Name, bool IsClosed, int MemberCount, int UpcomingMatches, DateTimeOffset FirstReportedAt,
    IReadOnlyList<SquadReportRow> Reports);

public sealed record SquadReportRow(string ReportedName, string? Note, DateTimeOffset CreatedAt);
