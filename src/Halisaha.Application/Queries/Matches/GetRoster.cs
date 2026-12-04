using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Matches;

/// <summary>
/// Kadrodaki bir oyuncu, herkesin göreceği hâliyle; <paramref name="IsMe"/> yalnızca isteyen için doğru.
/// <paramref name="Phone"/> (Dilim 14, G2): yalnızca <see cref="RosterPhones"/>'un üç koşulu tutunca dolu; filtre SQL'de,
/// koşulu tutmayan numara veritabanından hiç çıkmaz.
/// </summary>
public sealed record RosterPlayerResult(string DisplayName, Position Position, bool IsOrganizer, bool IsMe, string? Phone)
{
    // Kişisel veri ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Position = {Position}, IsOrganizer = {IsOrganizer}, IsMe = {IsMe}, HasPhone = {Phone is not null}");
        return true;
    }
}

/// <summary>Kadro: platform üyeleri ve adı olmayan dışarıdan gelenlerin sayısı.</summary>
public sealed record MatchRosterResult(IReadOnlyList<RosterPlayerResult> Players, int ExternalPlayerCount);

/// <summary>
/// Giriş yapmış herkes aynı kadroyu görür; farklar <c>isMe</c> (Dilim 13): "sen" yazmak için, ve <c>phone</c> (Dilim 14):
/// yalnızca kadrodakiler görür. ActorId token'dan gelir.
/// </summary>
public sealed record GetRosterQuery(Guid MatchId, Guid ActorId);

public sealed class GetRosterHandler(IMatchQueries matches, TimeProvider timeProvider)
{
    /// <summary>İptal edilmiş ve bitmiş maçın kadrosu da döner. Yoksa 404 <c>match.not_found</c>.</summary>
    public async Task<MatchRosterResult> HandleAsync(GetRosterQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        // "Şu an" telefon penceresi için (G2): sunucunun saati, istemcinin değil.
        return await matches.GetRosterAsync(query.MatchId, query.ActorId, timeProvider.GetUtcNow(), cancellationToken)
            ?? throw MatchQueryErrors.NotFound();
    }
}
