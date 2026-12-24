using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Queries.Matches;

/// <summary>
/// Kadrodaki bir oyuncu, herkesin göreceği hâliyle; <paramref name="IsMe"/> yalnızca isteyen için doğru.
/// <paramref name="Phone"/> (Dilim 14, G2): yalnızca <see cref="RosterPhones"/>'un üç koşulu tutunca dolu; filtre SQL'de,
/// koşulu tutmayan numara veritabanından hiç çıkmaz. <paramref name="PlayerId"/> (Dilim 16) yalnızca organizatöre dolu: düzeni
/// kaydetmek ve kadrodan çıkarmak için; filtre SQL'de. <paramref name="Team"/>, <paramref name="Line"/>, <paramref name="Order"/>:
/// organizatörün koyduğu yer, yalnızca sahayı kurmak için (cevapta oyuncu başına yok, sahada var).
/// </summary>
public sealed record RosterPlayerResult(
    string DisplayName, Position Position, bool IsOrganizer, bool IsMe, string? Phone,
    Team? Team = null, Position? Line = null, int? Order = null, Guid? PlayerId = null)
{
    /// <summary>
    /// Dilim 22 (N22-8): "12 maç · 3 kez MVP", yalnızca kişi kadroda göstermeyi seçtiyse; filtre SQL'de (telefon gibi):
    /// seçmeyenin sayıları veritabanından çıkmaz.
    /// </summary>
    public RosterRecordResult? Record { get; init; }

    /// <summary>
    /// Dilim 26 Parti 2 (V3 B, kadro kartı): bu satırın katılımı; yalnızca soran da kadrodaysa ve satır onun değilse. Kart buna göre
    /// açılır; kişinin Id'si istemciye verilmez, işlemler katılım üzerinden.
    /// </summary>
    public Guid? ParticipationId { get; init; }

    /// <summary>Kart: soranın (etkin) arkadaşıysa Id'si ("Profilini gör"); değilse <c>null</c>. Yalnızca <see cref="ParticipationId"/> doluyken.</summary>
    public Guid? FriendId { get; init; }

    /// <summary>Kart: soranın bu kişiye bekleyen arkadaşlık isteği var ("İstek gönderildi").</summary>
    public bool FriendRequestSent { get; init; }

    /// <summary>Dilim 29: forma rengi ve numarası; seçilmediyse <c>null</c> (baş harfler görünür).</summary>
    public JerseySummary? Jersey { get; init; }

    // Kişisel veri ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Position = {Position}, IsOrganizer = {IsOrganizer}, IsMe = {IsMe}, HasPhone = {Phone is not null}");
        return true;
    }
}

/// <summary>
/// Kadro: platform üyeleri ve adı olmayan dışarıdan gelenlerin sayısı. <paramref name="Type"/> ve <paramref name="Capacity"/>
/// sahaya dizmek için (Dilim 15). <see cref="Lineup"/>'ı sorgu değil handler doldurur: kural domain'de (<see cref="Lineups"/>).
/// Dilim 22: <paramref name="PlayedLineup"/> doluysa maç tamamlanmış ve fotoğrafı var; yerler ve dizilişler oynanan kadronun.
/// </summary>
public sealed record MatchRosterResult(
    IReadOnlyList<RosterPlayerResult> Players, int ExternalPlayerCount, MatchType Type, int Capacity,
    Formation? FormationA = null, Formation? FormationB = null, IReadOnlyList<RosterGuestResult>? Guests = null,
    PlayedLineupSource? PlayedLineup = null)
{
    public Lineup? Lineup { get; init; }

    /// <summary>+1'ler (Dilim 17); sorgu doldurmadıysa sayı kadar adsız, pozisyonsuz +1.</summary>
    public IReadOnlyList<RosterGuestResult> GuestList =>
        Guests ?? [.. Enumerable.Range(0, ExternalPlayerCount).Select(_ => new RosterGuestResult(Guid.Empty, null, null))];
}

/// <summary>
/// Kadrodaki bir +1 (Dilim 17): kısa adı ("Eren E.", yoksa <c>null</c>), organizatörün söylediği pozisyon ve sahadaki yeri
/// (organizatörün kararıysa). Platform üyesi değil: puan, telefon, profil yok.
/// </summary>
public sealed record RosterGuestResult(
    Guid Id, string? DisplayName, Position? Position, Team? Team = null, Position? Line = null, int? Order = null);

/// <summary>
/// Giriş yapmış herkes aynı kadroyu görür; farklar <c>isMe</c> (Dilim 13): "sen" yazmak için, ve <c>phone</c> (Dilim 14):
/// yalnızca kadrodakiler görür. ActorId token'dan gelir.
/// </summary>
public sealed record GetRosterQuery(Guid MatchId, Guid ActorId);

public sealed class GetRosterHandler(IMatchQueries matches, TimeProvider timeProvider)
{
    /// <summary>İptal edilmiş ve bitmiş maçın kadrosu da döner, sahasıyla. Yoksa 404 <c>match.not_found</c>.</summary>
    public async Task<MatchRosterResult> HandleAsync(GetRosterQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        // "Şu an" telefon penceresi için (G2): sunucunun saati, istemcinin değil.
        var roster = await matches.GetRosterAsync(query.MatchId, query.ActorId, timeProvider.GetUtcNow(), cancellationToken)
            ?? throw MatchQueryErrors.NotFound();

        // Saha (Dilim 15): kadro listesinin sırasıyla; yer, listedeki oyuncunun sırasını taşır.
        var players = roster.Players.Select((p, i) => new LineupPlayer(i, p.Position, p.Team, p.Line, p.Order)).ToList();
        var guests = roster.GuestList.Select((g, i) => new LineupGuest(i, g.Position, g.Team, g.Line, g.Order)).ToList();
        return roster with
        {
            Lineup = Lineups.Arrange(roster.Type, roster.Capacity, guests, players, roster.FormationA, roster.FormationB),
        };
    }
}

/// <summary>Kadrodaki bir oyuncunun maç ve MVP sayısı (Dilim 22); <see cref="GetMe.MatchRecordSummary"/> ile aynı sayım.</summary>
public sealed record RosterRecordResult(int Matches, int Mvps);
