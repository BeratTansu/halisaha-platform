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
    DateTimeOffset? CompletedAt = null);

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
    MatchViewer Viewer);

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
            ViewerActions.For(state, match.Viewer.ToFacts(), match.ViewerHasProfile, PostMatchWindows.Of(match.Status, match.CompletedAt, now)));
    }
}
