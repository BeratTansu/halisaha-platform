using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Matches;

/// <summary>
/// Kadrodaki bir oyuncu, puanlayanın gözünden: yoklaması ve puanlayanın ona verdiği puan (vermediyse <c>null</c>). Dilim 22:
/// oynanan yeri (fotoğraftan) ve bu maçta aldığı puan sayısı (yalnızca sıralama için; cevaba çıkmaz).
/// </summary>
public sealed record RatingSheetRowResult(
    Guid PlayerId, string DisplayName, Position Position, bool IsOrganizer, Attendance Attendance, int? MyScore,
    Team? PlayedTeam = null, Position? PlayedLine = null, int? PlayedOrder = null, int ReceivedCount = 0);

/// <summary>Veritabanından gelen ham hâl: bütün kadro. Kime ne gösterileceğine handler karar verir.</summary>
public sealed record MatchRatingSnapshot(
    MatchStatus Status, DateTimeOffset? CompletedAt, IReadOnlyList<RatingSheetRowResult> Players,
    bool HasPlayedLineup = false, Formation? PlayedFormationA = null, Formation? PlayedFormationB = null)
{
    /// <summary>Dilim 22 (N22-8): MVP oylaması için +1'ler (maçtaki sırasıyla), açıklanma anı ve puanlayanın verdiği oy.</summary>
    public IReadOnlyList<MvpGuestRow> Guests { get; init; } = [];

    public DateTimeOffset? MvpRevealedAt { get; init; }

    public bool IsPaired { get; init; }

    /// <summary>Rakip takımın adayları (Karar 42-7); platformda rakip yoksa <c>null</c>.</summary>
    public OpponentMvpRow? Opponent { get; init; }

    /// <summary>Puanlayanın oyu, ham hâliyle (iki sütun); <see cref="MyVote"/> ikisinden kurulur.</summary>
    public Guid? MyVotePlayerId { get; init; }

    public Guid? MyVoteGuestId { get; init; }

    public MvpCandidate? MyVote =>
        MyVotePlayerId is null && MyVoteGuestId is null ? null : new MvpCandidate(MyVotePlayerId, MyVoteGuestId);
}

/// <summary>Maçtaki bir +1, MVP adayı olarak: kısa adı (yoksa <c>null</c>).</summary>
public sealed record MvpGuestRow(Guid Id, string? DisplayName);

/// <summary>Rakip maçtaki "geldi" olan üyeler ve +1'ler, takımın adıyla.</summary>
public sealed record OpponentMvpRow(DateTimeOffset? CompletedAt, string SquadName, IReadOnlyList<MvpGuestRow> Players, IReadOnlyList<MvpGuestRow> Guests);

/// <summary>
/// MVP adayı (Dilim 22): bir üye ya da bir +1. <c>DisplayName</c> "Ad S." ya da +1'in kısa adı; adsız +1'de <c>null</c> (istemci
/// "Ahmet Y.'nin +1'i" yazar, <see cref="MvpSheetResult.OrganizerName"/> ile).
/// </summary>
/// <param name="OpponentName">Rakip takımın adayıysa takımının adı; kendi takımımda <c>null</c>.</param>
public sealed record MvpCandidateResult(Guid? PlayerId, Guid? GuestId, string? DisplayName, string? OpponentName = null);

/// <summary>
/// MVP oylaması (Dilim 22, N22-8): şu an oy verebilir misin, ne zamana kadar, kime, ve verdiğin oy. Adaylar iki takımdan da:
/// "geldi" olan üyeler (sen hariç) ve +1'ler. Kimin kime oy verdiği ve oy sayıları burada yok; yalnızca senin oyun.
/// </summary>
public sealed record MvpSheetResult(
    bool CanVote, DateTimeOffset? VotableUntil, MvpCandidate? MyVote, string OrganizerName, IReadOnlyList<MvpCandidateResult> Candidates)
{
    /// <summary>Oylama henüz açılmadıysa en geç açılacağı an: bağlı maçta rakibin de maçı tamamlaması beklenir.</summary>
    public DateTimeOffset? OpensAt { get; init; }
}

/// <summary>
/// Puanlayabileceğin oyuncu ve ona verdiğin puan. Yoklaması gösterilmez: listede olmak zaten "geldi" demek. Dilim 22: bu maçtaki
/// rolü (hat, taraf; fotoğraf yoksa <c>null</c>), hattaki sırası ("mevkiye göre" sıralamak için) ve puanlanacak özellikler.
/// </summary>
public sealed record RateablePlayerResult(
    Guid PlayerId, string DisplayName, Position Position, bool IsOrganizer, int? MyScore,
    Position? PlayedLine = null, PlayingSide? PlayedSide = null, int? PlayedOrder = null, IReadOnlyList<PlayerAttribute>? Attributes = null);

/// <summary>
/// Puan sayfası: şu an puan verebilir misin, ne zamana kadar, kime. <c>RatableUntil</c> maç tamamlanmadıysa <c>null</c>.
/// </summary>
public sealed record RatingSheetResult(bool CanRate, DateTimeOffset? RatableUntil, IReadOnlyList<RateablePlayerResult> Players)
{
    /// <summary>Dilim 22: MVP oylaması; puanlayan "geldi" değilse oy veremez ve aday listesi boş.</summary>
    public MvpSheetResult? Mvp { get; init; }
}

public sealed record GetRatingSheetQuery(Guid ActorId, Guid MatchId);

/// <summary>
/// Kadrodaki oyuncu kendi puan sayfasını görür; kadroda olmayan 403 <c>rating.not_participant</c>, maç yoksa 404.
/// Liste yalnızca puanlayan "geldi" ise dolar ve yalnızca "geldi" olan diğer oyuncuları içerir. Listede olmamak "gelmedi"
/// mi "işaretlenmedi" mi söylemez: ham "gelmedi" kaydı yine yalnızca organizatör ve kişinin kendisinde kalır (G3).
/// Kendisine gelen puanlar burada yok (G4).
/// Dilim 22 (N22-7): oynanan kadrosu olan maçta yalnızca kendi takımın; liste "az puan alan" sırasıyla (bu maçta en az puan
/// almış önce, eşitse kadro sırası). Sıra gösterilir, sayı gösterilmez.
/// </summary>
public sealed class GetRatingSheetHandler(IMatchQueries matches, TimeProvider timeProvider)
{
    public async Task<RatingSheetResult> HandleAsync(GetRatingSheetQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var snapshot = await matches.GetRatingSheetAsync(query.MatchId, query.ActorId, cancellationToken)
            ?? throw MatchQueryErrors.NotFound();

        var me = snapshot.Players.SingleOrDefault(p => p.PlayerId == query.ActorId) ?? throw RatingErrors.NotParticipant();

        var ratableUntil = snapshot is { Status: MatchStatus.Completed, CompletedAt: { } completedAt }
            ? completedAt + MatchRules.RatingWindow
            : (DateTimeOffset?)null;

        if (me.Attendance != Attendance.Present)
        {
            return new RatingSheetResult(false, ratableUntil, []) { Mvp = MvpSheet(snapshot, query.ActorId, present: false, timeProvider.GetUtcNow()) };
        }

        var now = timeProvider.GetUtcNow();
        var canRate = ratableUntil is { } until && now <= until;

        return new RatingSheetResult(
            canRate,
            ratableUntil,
            [.. snapshot.Players
                .Select((p, index) => (Player: p, Index: index))
                .Where(x => x.Player.PlayerId != query.ActorId && x.Player.Attendance == Attendance.Present)
                .Where(x => !snapshot.HasPlayedLineup || x.Player.PlayedTeam == me.PlayedTeam)
                .OrderBy(x => snapshot.HasPlayedLineup ? x.Player.ReceivedCount : 0)
                .ThenBy(x => x.Index)
                .Select(x => Rateable(snapshot, x.Player))])
        {
            Mvp = MvpSheet(snapshot, query.ActorId, present: true, now),
        };
    }

    private static MvpSheetResult MvpSheet(MatchRatingSnapshot snapshot, Guid actorId, bool present, DateTimeOffset now)
    {
        var window = snapshot is { Status: MatchStatus.Completed, CompletedAt: { } completedAt }
            ? MvpWindow.Of(completedAt, snapshot.IsPaired, snapshot.Opponent?.CompletedAt)
            : null;
        var open = present && snapshot.MvpRevealedAt is null && window?.IsOpenAt(now) == true;
        var organizer = snapshot.Players.FirstOrDefault(p => p.IsOrganizer)?.DisplayName ?? "";
        IReadOnlyList<MvpCandidateResult> candidates = !present ? [] :
        [
            .. snapshot.Players
                .Where(p => p.PlayerId != actorId && p.Attendance == Attendance.Present)
                .Select(p => new MvpCandidateResult(p.PlayerId, null, p.DisplayName)),
            .. snapshot.Guests.Select(g => new MvpCandidateResult(null, g.Id, g.DisplayName)),
            .. snapshot.Opponent is not { } opponent ? [] : opponent.Players
                .Where(p => p.Id != actorId)
                .Select(p => new MvpCandidateResult(p.Id, null, p.DisplayName, opponent.SquadName))
                .Concat(opponent.Guests.Select(g => new MvpCandidateResult(null, g.Id, g.DisplayName, opponent.SquadName))),
        ];

        return new MvpSheetResult(open && snapshot.MyVote is null, window?.ClosesAt, snapshot.MyVote, organizer, candidates)
        {
            OpensAt = present && snapshot.MvpRevealedAt is null && window is { } later && now < later.OpensAt ? later.OpensAt : null,
        };
    }

    private static RateablePlayerResult Rateable(MatchRatingSnapshot snapshot, RatingSheetRowResult p)
    {
        if (!snapshot.HasPlayedLineup || p is not { PlayedTeam: { } team, PlayedLine: { } line, PlayedOrder: { } order }
            || (team == Team.A ? snapshot.PlayedFormationA : snapshot.PlayedFormationB) is not { } formation)
        {
            return new RateablePlayerResult(p.PlayerId, p.DisplayName, p.Position, p.IsOrganizer, p.MyScore, Attributes: []);
        }

        return new RateablePlayerResult(
            p.PlayerId, p.DisplayName, p.Position, p.IsOrganizer, p.MyScore,
            line, PlayedRoles.SideOf(team, formation, line, order), order,
            RatingAttributes.For(hasPlayedLineup: true, line));
    }
}
