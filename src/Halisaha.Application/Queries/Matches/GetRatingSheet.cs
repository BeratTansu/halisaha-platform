using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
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
    bool HasPlayedLineup = false, Formation? PlayedFormationA = null, Formation? PlayedFormationB = null);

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
public sealed record RatingSheetResult(bool CanRate, DateTimeOffset? RatableUntil, IReadOnlyList<RateablePlayerResult> Players);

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
            return new RatingSheetResult(false, ratableUntil, []);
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
                .Select(x => Rateable(snapshot, x.Player))]);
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
