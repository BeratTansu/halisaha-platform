using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Squads;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Opponents;

/// <summary>Takım karnesi: yalnızca iki takımın da onayladığı skorlardan hesaplanır, saklanmaz (Karar 42). Maç sayısı skorsuzları da sayar.</summary>
public sealed record SquadRecord(int Played, int Won, int Drawn, int Lost);

/// <summary>
/// "Rakip bul"daki bir satır: sahası olmayan ilan (<see cref="AdId"/>, <see cref="Day"/>, <see cref="Slot"/>) ya da sahası hazır maç
/// (<see cref="MatchId"/>, <see cref="StartsAt"/>, <see cref="VenueName"/>).
/// </summary>
/// <param name="IsMine">İsteyen bu takımın üyesi: teklif düğmesi yok.</param>
public sealed record OpponentAdResult(
    Guid? AdId, Guid? MatchId, SquadBadge Squad, string DistrictName, DateOnly? Day, AvailabilitySlots? Slot, DateTimeOffset? StartsAt,
    string? VenueName, int TeamSize, Tempo? Tempo, int? PricePerPlayer, SquadRecord Record, bool IsMine);

public sealed record MySquadAdResult(Guid Id, DateOnly Day, AvailabilitySlots Slot, int TeamSize, Tempo? Tempo, DateTimeOffset ExpiresAt);

/// <param name="Other">Karşı takım.</param>
/// <param name="CommonPlayers">İki takımda da olan etkin üye sayısı.</param>
/// <param name="CanCounter">"Başka saat öner": kendi maçımızın saatine gelen teklifte yok.</param>
public sealed record SquadOfferResult(
    Guid Id, SquadBadge Other, SquadRecord Record, DateTimeOffset StartsAt, int VenueId, string VenueName, string DistrictName, int TeamSize,
    int? PricePerPlayer, Tempo? Tempo, DateTimeOffset ExpiresAt, int CommonPlayers, bool CanCounter, bool SentByMe);

public sealed record PastOpponentResult(SquadBadge Squad, DateTimeOffset LastPlayedAt, int? Us, int? Them, bool CanOffer);

/// <summary>Takımın rakip işleri; yalnızca yöneticilere.</summary>
public sealed record SquadBoardResult(
    SquadBadge Squad, Tempo? Tempo, Guid? OfferCode, IReadOnlyList<MySquadAdResult> Ads, IReadOnlyList<SquadOfferResult> Incoming,
    IReadOnlyList<SquadOfferResult> Outgoing, IReadOnlyList<PastOpponentResult> PastOpponents);

/// <summary>Teklif formunun başı: kime gidiyor, onlar ne yazdı, kaç ortak oyuncu var.</summary>
public sealed record OfferTargetResult(
    SquadBadge Squad, string DistrictName, int ProvinceId, SquadRecord Record, int MemberCount, int CommonPlayers, DateOnly? Day, AvailabilitySlots? Slot,
    DateTimeOffset? StartsAt, string? VenueName, int? TeamSize, Tempo? Tempo, int? PricePerPlayer);

public sealed record PairingChangeResult(bool ByUs, int VenueId, string VenueName, DateTimeOffset StartsAt);

/// <param name="AcceptedAt">Cevap gelmezse skorun kabul edileceği an; uzlaşıldıysa ya da 14 günlük süreyi aşıyorsa boş.</param>
public sealed record PairingScoreResult(int Us, int Them, bool ByUs, bool IsAgreed, DateTimeOffset? AcceptedAt);

/// <summary>Maç sayfasındaki rakip bölümü; bu maçın gözünden.</summary>
/// <param name="OrganizerPhone">Yalnızca iki maçın organizatörüne, maç bitene kadar ve sahibi kadroda numarasını açtıysa.</param>
/// <param name="CanManage">İsteyen bizim takımın yöneticisi ya da maçın organizatörü: saha, değişiklik ve skor onun.</param>
public sealed record PairingResult(
    Guid OpponentMatchId, SquadBadge Us, SquadBadge Them, string OrganizerName, string? OrganizerPhone, bool WeBook, bool VenueIsBooked, bool CanManage,
    PairingChangeResult? Change, PairingScoreResult? Score, bool CanWriteScore, bool IsOver);

/// <summary>Veritabanından gelen hâli: skor A/B yönünde, saatler ham.</summary>
public sealed record PairingRow(
    Guid OpponentMatchId, SquadBadge Us, SquadBadge Them, string OrganizerName, string? OrganizerPhone, Team Side, Team BookedBy, bool VenueIsBooked,
    bool ViewerIsOrganizer, SquadRole? ViewerRole, Team? ChangeBy, int? ChangeVenueId, string? ChangeVenueName, DateTimeOffset? ChangeStartsAt,
    Team? ScoreBy, int? ScoreA, int? ScoreB, DateTimeOffset? ScoreProposedAt, bool ScoreIsAgreed, MatchStatus Status, DateTimeOffset StartsAt,
    DateTimeOffset? FirstCompletedAt);

public sealed record SearchOpponentsQuery(Guid ActorId, int? DistrictId);

/// <summary>"Rakip bul": seçilen ilçenin ili, ilçedekiler önce. Gün ve tempo süzgeci istemcide: liste kısa ve bir kerede gelir. 400 ilçe yok.</summary>
public sealed class SearchOpponentsHandler(IOpponentQueries opponents, TimeProvider timeProvider)
{
    public const int MaxListed = 100;

    public Task<IReadOnlyList<OpponentAdResult>> HandleAsync(SearchOpponentsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.DistrictId is { } districtId
            ? opponents.SearchAsync(districtId, query.ActorId, timeProvider.GetUtcNow(), MaxListed, cancellationToken)
            : throw Domain.Common.DomainException.Validation("opponents.district_required", "Choose a district.");
    }
}

public sealed record GetSquadBoardQuery(Guid ActorId, Guid SquadId);

public sealed class GetSquadBoardHandler(ISquadQueries squads, IOpponentQueries opponents, TimeProvider timeProvider)
{
    public async Task<SquadBoardResult> HandleAsync(GetSquadBoardQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await SquadAccess.EnsureManagerAsync(squads, query.SquadId, query.ActorId, cancellationToken);
        return await opponents.GetBoardAsync(query.SquadId, query.ActorId, timeProvider.GetUtcNow(), cancellationToken);
    }
}

public sealed record GetOfferTargetQuery(Guid ActorId, Guid SquadId, Commands.Opponents.OfferTarget Target);

/// <summary>Teklif formunu açar. Göndermeyle aynı erişim: ilan, rakip arayan maç, bağlantı ya da eski rakip; başka takım 403/404.</summary>
public sealed class GetOfferTargetHandler(ISquadQueries squads, IOpponentQueries queries, IOpponentRepository opponents, TimeProvider timeProvider)
{
    public async Task<OfferTargetResult> HandleAsync(GetOfferTargetQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        query.Target.EnsureOne();
        await SquadAccess.EnsureManagerAsync(squads, query.SquadId, query.ActorId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (query.Target.SquadId is { } squadId && !await opponents.HavePlayedAsync(query.SquadId, squadId, now, cancellationToken))
        {
            throw OfferErrors.NotReachable();
        }

        return await queries.GetTargetAsync(query.SquadId, query.Target, now, cancellationToken)
            ?? throw (query.Target.Code is not null ? OfferErrors.LinkInvalid() : OfferErrors.AdClosed());
    }
}

public sealed record GetPairingQuery(Guid ActorId, Guid MatchId);

/// <summary>Maçın rakibi; platformda rakibi yoksa <c>null</c>. Maç sayfası gibi giriş yapan herkese açık, telefon hariç.</summary>
public sealed class GetPairingHandler(IOpponentQueries opponents, TimeProvider timeProvider)
{
    public async Task<PairingResult?> HandleAsync(GetPairingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var now = timeProvider.GetUtcNow();
        if (await opponents.GetPairingAsync(query.MatchId, query.ActorId, now, cancellationToken) is not { } row)
        {
            return null;
        }

        var canManage = row.ViewerIsOrganizer || row.ViewerRole is SquadRole.Captain or SquadRole.Deputy;
        var started = now >= row.StartsAt;
        var deadline = row.FirstCompletedAt + MatchRules.StatsApprovalWindow;
        var acceptedAt = row.ScoreProposedAt + Domain.Entities.MatchPairing.ScoreSilence;
        return new PairingResult(
            row.OpponentMatchId, row.Us, row.Them, row.OrganizerName, row.OrganizerPhone, row.BookedBy == row.Side, row.VenueIsBooked, canManage,
            row is { ChangeBy: { } by, ChangeVenueId: { } venueId, ChangeVenueName: { } venueName, ChangeStartsAt: { } startsAt } && !started
                ? new PairingChangeResult(by == row.Side, venueId, venueName, startsAt)
                : null,
            row is { ScoreBy: { } writer, ScoreA: { } a, ScoreB: { } b }
                ? new PairingScoreResult(
                    row.Side == Team.A ? a : b, row.Side == Team.A ? b : a, writer == row.Side, row.ScoreIsAgreed,
                    row.ScoreIsAgreed || acceptedAt > deadline ? null : acceptedAt)
                : null,
            CanWriteScore: canManage && row.Status == MatchStatus.Completed && !row.ScoreIsAgreed && now <= deadline,
            IsOver: deadline is { } end && now > end);
    }
}

internal static class SquadAccess
{
    public static async Task EnsureManagerAsync(ISquadQueries squads, Guid squadId, Guid actorId, CancellationToken cancellationToken)
    {
        if ((await squads.GetRoleAsync(squadId, actorId, cancellationToken) ?? throw SquadErrors.NotFound()) == SquadRole.Player)
        {
            throw SquadErrors.NotManager();
        }
    }
}
