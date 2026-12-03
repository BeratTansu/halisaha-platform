using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Matches;

/// <summary>Kadrodaki bir oyuncu, puanlayanın gözünden: yoklaması ve puanlayanın ona verdiği puan (vermediyse <c>null</c>).</summary>
public sealed record RatingSheetRowResult(
    Guid PlayerId, string DisplayName, Position Position, bool IsOrganizer, Attendance Attendance, int? MyScore);

/// <summary>Veritabanından gelen ham hâl: bütün kadro. Kime ne gösterileceğine handler karar verir.</summary>
public sealed record MatchRatingSnapshot(MatchStatus Status, DateTimeOffset? CompletedAt, IReadOnlyList<RatingSheetRowResult> Players);

/// <summary>Puanlayabileceğin oyuncu ve ona verdiğin puan. Yoklaması gösterilmez: listede olmak zaten "geldi" demek.</summary>
public sealed record RateablePlayerResult(Guid PlayerId, string DisplayName, Position Position, bool IsOrganizer, int? MyScore);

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
                .Where(p => p.PlayerId != query.ActorId && p.Attendance == Attendance.Present)
                .Select(p => new RateablePlayerResult(p.PlayerId, p.DisplayName, p.Position, p.IsOrganizer, p.MyScore))]);
    }
}
