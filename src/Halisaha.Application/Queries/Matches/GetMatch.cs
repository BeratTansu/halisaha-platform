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
    VenueResult Venue);

/// <summary>Maç detayı: görünen durum ve eksik oyuncu sayısı hesaplanmış hâli.</summary>
public sealed record MatchDetailResult(
    Guid Id,
    MatchType Type,
    MatchState State,
    DateTimeOffset StartsAt,
    int Capacity,
    int MissingPlayers,
    string? Description,
    string OrganizerDisplayName,
    VenueResult Venue);

/// <summary>Kullanıcıya özel değil: ActorId taşımaz (L2b), giriş yapmış herkes aynı cevabı görür.</summary>
public sealed record GetMatchQuery(Guid MatchId);

public sealed class GetMatchHandler(IMatchQueries matches, TimeProvider timeProvider)
{
    /// <summary>İptal edilmiş ve tamamlanmış maç da döner (paylaşılan bağlantı kırılmasın). Yoksa 404 <c>match.not_found</c>.</summary>
    public async Task<MatchDetailResult> HandleAsync(GetMatchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var match = await matches.GetAsync(query.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();

        var missingPlayers = Match.CountMissing(match.Capacity, match.ExternalPlayerCount, match.RosterCount);
        var now = timeProvider.GetUtcNow();

        return new MatchDetailResult(
            match.Id,
            match.Type,
            MatchStates.Of(match.Status, match.StartsAt, missingPlayers, now),
            match.StartsAt,
            match.Capacity,
            missingPlayers,
            match.Description,
            match.OrganizerDisplayName,
            match.Venue);
    }
}
