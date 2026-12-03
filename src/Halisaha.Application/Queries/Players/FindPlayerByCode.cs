using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Players;

/// <summary>Kodla bulunan oyuncu: "Ad S." ve pozisyon. PlayerId davet için. Seviye, özet, ilçe, iletişim yok.</summary>
public sealed record PlayerLookupResult(Guid PlayerId, string DisplayName, Position Position);

/// <summary>Kullanıcının yazdığı kod, olduğu gibi ("hs-7k2q 9mxa" de olur); handler normalize eder.</summary>
public sealed record FindPlayerByCodeQuery(string? Code);

/// <summary>
/// Tam eşleşme (Dilim 10): 400 <c>player.invalid_code</c> kod biçimi bozuk (veritabanına gitmeden), 404
/// <c>player.not_found</c> böyle bir kod yok. Kendi kodunu yazan kendini bulur; davet o adımda reddedilir.
/// </summary>
public sealed class FindPlayerByCodeHandler(IUserQueries users)
{
    public async Task<PlayerLookupResult> HandleAsync(FindPlayerByCodeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (!PlayerCodes.TryNormalize(query.Code, out var code))
        {
            throw PlayerErrors.InvalidCode();
        }

        return await users.FindPlayerByCodeAsync(code, cancellationToken) ?? throw PlayerErrors.NotFound();
    }
}
