using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Queries.Matches;

/// <summary>
/// Veritabanından gelen ham maç bilgisi: saklanan gerçekler, "şu an"dan bağımsız. Görünen durum ve eksik oyuncu
/// handler'da domain kuralıyla hesaplanır; SQL'de ikinci bir kopyası yazılmaz.
/// </summary>
/// <param name="OrganizerDisplayName">"Ahmet Y." (G1): soyadın yalnızca ilk harfi veritabanından çıkar.</param>
/// <param name="Viewer">İsteyen kullanıcının bu maçla ilgili gerçekleri (Dilim 13), aynı SQL komutunda.</param>
/// <param name="ViewerHasProfile">Oyuncu profili var mı: yoksa (admin) hiçbir düğme yok.</param>
public sealed record MatchSnapshot(
    Guid Id,
    MatchType Type,
    MatchStatus Status,
    DateTimeOffset StartsAt,
    int Capacity,
    int ExternalPlayerCount,
    int RosterCount,
    string? Description,
    string OrganizerDisplayName,
    VenueResult Venue,
    MatchViewerRow Viewer,
    bool ViewerHasProfile,
    DateTimeOffset? CompletedAt = null)
{
    /// <summary>Dilim 22 (N22-8): MVP açıklandıysa anı ve kazananlar (beraberlikte birden çok; oy yetmediyse boş).</summary>
    public DateTimeOffset? MvpRevealedAt { get; init; }

    public IReadOnlyList<MvpWinnerResult> MvpWinners { get; init; } = [];

    public int? PricePerPlayer { get; init; }

    public bool RepeatsWeekly { get; init; }

    public bool NextWeekOpened { get; init; }

    /// <summary>Haftalık soruya cevap bekleyenlerin sayısı; yerlerinin tutulup tutulmadığını handler hesaplar.</summary>
    public int UnansweredCalls { get; init; }

    public bool ViewerIsCalled { get; init; }

    public Tempo? Tempo { get; init; }

    /// <summary>Karar 42: takım maçıysa takımı ve isteyenin oradaki yeri.</summary>
    public MatchSquadRow? Squad { get; init; }
}

/// <summary>Maç sayfasındaki takım bölümünün saklanan gerçekleri. Kapanmış takımda <paramref name="Role"/> yok.</summary>
public sealed record MatchSquadRow(
    Guid Id, string Name, JerseyColor Color, bool IsAnnounced, bool IsListed, SquadRole? Role, bool? MyAnswer, int Coming, int Waiting)
{
    public Guid? OpponentMatchId { get; init; }

    public bool SeeksOpponent { get; init; }
}

/// <summary>
/// Haftalık maç (Dilim 35). <paramref name="Repeats"/>: haftaya kendiliğinden açılacak. <paramref name="NextOpened"/>: açıldı, tekrar artık
/// yeni maçta. <paramref name="HeldSpots"/>: geçen haftaların kadrosu cevap verene dek tutulan yer. <paramref name="AskedMe"/>: isteyene
/// "bu hafta var mısın?" soruldu, cevabı bekleniyor.
/// </summary>
public sealed record WeeklyResult(bool Repeats, bool NextOpened, int HeldSpots, bool AskedMe);

/// <summary>
/// Maçın oyuncusu (Dilim 22): üyenin "Ad S."i (silinmişse anonim ad) ya da +1'in kısa adı; adsız +1'de <c>null</c> (istemci
/// organizatörün adıyla "Ahmet Y.'nin +1'i" yazar). Oy sayısı yok (N22-8: ad gösterilir, sayı gösterilmez).
/// </summary>
public sealed record MvpWinnerResult(string? DisplayName, bool IsGuest);

/// <summary>MVP sonucu: açıklandı; <see cref="Winners"/> boşsa oy yetmedi.</summary>
public sealed record MvpResult(IReadOnlyList<MvpWinnerResult> Winners);

/// <summary>Maç detayı: görünen durum, eksik oyuncu sayısı ve isteyenin düğmeleri hesaplanmış hâli.</summary>
public sealed record MatchDetailResult(
    Guid Id,
    MatchType Type,
    MatchState State,
    DateTimeOffset StartsAt,
    int Capacity,
    int MissingPlayers,
    string? Description,
    string OrganizerDisplayName,
    VenueResult Venue,
    MatchViewer Viewer)
{
    /// <summary>Dilim 22: açıklanmış MVP sonucu; açıklanmadıysa <c>null</c>.</summary>
    public MvpResult? Mvp { get; init; }

    /// <summary>Dilim 34: kişi başı ücret, TL; yazılmadıysa <c>null</c>.</summary>
    public int? PricePerPlayer { get; init; }

    public WeeklyResult Weekly { get; init; } = new(false, false, 0, false);

    /// <summary>Karar 42: maçın havası; seçilmediyse <c>null</c>.</summary>
    public Tempo? Tempo { get; init; }

    /// <summary>Karar 42: takım maçı değilse <c>null</c>.</summary>
    public Squads.MatchSquadResult? Squad { get; init; }
}

/// <summary>
/// Maçın kendisi herkese aynı; <c>viewer</c> bloğu isteyene özel (Dilim 13): yalnızca kendi durumunu taşır, başkasınınkini
/// değil. <see cref="ActorId"/> token'dan gelir.
/// </summary>
public sealed record GetMatchQuery(Guid MatchId, Guid ActorId);

public sealed class GetMatchHandler(IMatchQueries matches, TimeProvider timeProvider)
{
    /// <summary>İptal edilmiş ve tamamlanmış maç da döner (paylaşılan bağlantı kırılmasın). Yoksa 404 <c>match.not_found</c>.</summary>
    public async Task<MatchDetailResult> HandleAsync(GetMatchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        var match = await matches.GetAsync(query.MatchId, query.ActorId, cancellationToken) ?? throw MatchQueryErrors.NotFound();

        var missingPlayers = Match.CountMissing(match.Capacity, match.ExternalPlayerCount, match.RosterCount);
        var now = timeProvider.GetUtcNow();
        var state = MatchStates.Of(match.Status, match.StartsAt, missingPlayers, now);

        return new MatchDetailResult(
            match.Id,
            match.Type,
            state,
            match.StartsAt,
            match.Capacity,
            missingPlayers,
            match.Description,
            match.OrganizerDisplayName,
            match.Venue,
            // Düğmeler de aynı "şu an"ın durumundan: saat 20:00'yi geçince "Başvur" kendiliğinden kalkar.
            // Maç sonrası pencereler de (Dilim 14): komutların kullandığı kuraldan, aynı "şu an"la.
            ViewerActions.For(state, match.Viewer.ToFacts(), match.ViewerHasProfile, PostMatchWindows.Of(match.Status, match.CompletedAt, now)))
        {
            Mvp = match.MvpRevealedAt is null ? null : new MvpResult(match.MvpWinners),
            PricePerPlayer = match.PricePerPlayer,
            Tempo = match.Tempo,
            Squad = match.Squad is { } squad ? SquadBlock(squad, state) : null,
            Weekly = new WeeklyResult(
                match.RepeatsWeekly,
                match.NextWeekOpened,
                state == MatchState.Open && WeeklyMatches.AreSpotsHeld(match.StartsAt, now) ? Math.Min(match.UnansweredCalls, missingPlayers) : 0,
                match.ViewerIsCalled),
        };
    }

    /// <summary>Sayılar ve cevabım yalnızca üyeye; "kadroyu seç" yalnızca başlamamış maçta yöneticiye.</summary>
    private static Squads.MatchSquadResult SquadBlock(MatchSquadRow squad, MatchState state)
    {
        var isMember = squad.Role is not null;
        return new Squads.MatchSquadResult(
            squad.Id, squad.Name, squad.Color, squad.IsAnnounced, squad.IsListed, isMember,
            CanManage: squad.Role is (SquadRole.Captain or SquadRole.Deputy) && state is (MatchState.Open or MatchState.Full),
            squad.MyAnswer, isMember ? squad.Coming : null, isMember ? squad.Waiting : null)
        {
            OpponentMatchId = squad.OpponentMatchId,
            SeeksOpponent = squad.SeeksOpponent,
        };
    }
}
