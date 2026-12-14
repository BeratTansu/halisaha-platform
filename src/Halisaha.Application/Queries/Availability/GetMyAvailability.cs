using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Availability;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Availability;

/// <summary>
/// Kendi müsaitliğin (V3 A şeridi ve formun dolu açılışı): önümüzdeki yedi günden seçili tarihler, dilimler ve pozisyonlar tek tek,
/// ilçeler adlarıyla (ilk sıradaki profil ilçesi değil, seçim sırası), görünürlük, tekrar ve bitiş anı (kalan süre istemcide).
/// </summary>
public sealed record AvailabilityResult(
    IReadOnlyList<DateOnly> Days,
    IReadOnlyList<AvailabilitySlots> Slots,
    IReadOnlyList<PositionSet> Positions,
    IReadOnlyList<LocationSummary> Districts,
    AvailabilityVisibility Visibility,
    bool Repeats,
    DateTimeOffset ExpiresAt);

/// <summary><c>GET /api/me/availability</c>. HİÇBİR ŞEY YAZMAZ. Yoksa ya da süresi dolduysa <c>null</c> (204).</summary>
public sealed class GetMyAvailabilityHandler(IAvailabilityRepository availability, ILocationQueries locations, TimeProvider timeProvider)
{
    public async Task<AvailabilityResult?> HandleAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var row = await availability.GetAsync(actorId, cancellationToken);
        if (row is null || !row.IsActive(now))
        {
            return null;
        }

        var names = (await locations.GetDistrictsAsync(row.DistrictIds, cancellationToken)).ToDictionary(d => d.Id, d => d.Name);
        return new AvailabilityResult(
            row.UpcomingDays(AvailabilityClock.Today(now), AvailabilityClock.Zone),
            Singles(row.Slots, AvailabilitySlots.Any),
            Singles(row.Positions, PositionSet.Any),
            [.. row.DistrictIds.Where(names.ContainsKey).Select(id => new LocationSummary(id, names[id]))],
            row.Visibility,
            row.Repeats,
            row.ExpiresAt);
    }

    /// <summary>Bayrağı tek değerlere ayırır, küçükten büyüğe; <c>Any</c> ayrılmaz (form "Fark etmez"i ayrı çip gösterir).</summary>
    private static IReadOnlyList<T> Singles<T>(T flags, T any) where T : struct, Enum =>
        flags.Equals(any)
            ? [any]
            : [.. Enum.GetValues<T>().Where(v => !v.Equals(any) && Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture) != 0 && flags.HasFlag(v))];
}
