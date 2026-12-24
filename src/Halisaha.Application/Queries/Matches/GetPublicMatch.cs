using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Queries.Matches;

/// <summary>
/// Paylaşılan maçın girişsiz görünen kısmı (Dilim 37): ne zaman, nerede, kaç kişi eksik. Kişi bilgisi SQL'de bile seçilmez: organizatör,
/// kadro, sahanın telefonu yok; açıklama da yok, çünkü serbest metindir ve içine ad ya da numara yazılabilir.
/// </summary>
public sealed record PublicMatchRow(
    MatchType Type, MatchStatus Status, DateTimeOffset StartsAt, int Capacity, int GuestCount, int RosterCount, int? PricePerPlayer,
    string VenueName, string VenueAddress, double Latitude, double Longitude, string DistrictName, string ProvinceName,
    VenueCover? Cover, IReadOnlyList<int> TeamSizes, bool? HasShower, bool? HasParking);

public sealed record PublicMatchResult(PublicMatchRow Match, MatchState State, int MissingPlayers);

public sealed record GetPublicMatchQuery(Guid MatchId);

public sealed class GetPublicMatchHandler(IMatchQueries matches, TimeProvider timeProvider)
{
    public async Task<PublicMatchResult> HandleAsync(GetPublicMatchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var match = await matches.GetPublicAsync(query.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        var missing = Match.CountMissing(match.Capacity, match.GuestCount, match.RosterCount);
        return new PublicMatchResult(match, MatchStates.Of(match.Status, match.StartsAt, missing, timeProvider.GetUtcNow()), missing);
    }
}
