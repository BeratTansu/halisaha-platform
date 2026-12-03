using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Requests;

/// <summary>
/// Organizatörün göreceği bir başvuru: kim (yalnızca "Ad S."), ne oynar, ne zaman başvurdu ve özeti (Dilim 9, karar 2A).
/// <c>PlayerId</c> özet için; API cevabına çıkmaz. <c>Stats</c> sorgudan boş gelir, handler doldurur. <c>Type</c> (Dilim 10):
/// liste bekleyen davetleri de içerir; organizatör cevap bekleyen davetini görür ve geri çekebilir (karar 2B).
/// </summary>
public sealed record PendingApplicationResult(
    Guid RequestId,
    RequestType Type,
    Guid PlayerId,
    string PlayerDisplayName,
    Position Position,
    int SkillLevel,
    DateTimeOffset AppliedAt,
    PlayerStatsSummary? Stats);

/// <summary>Kullanıcıya özel: yalnızca maçın organizatörü görür, bu yüzden ActorId taşır (token'dan).</summary>
public sealed record ListPendingApplicationsQuery(Guid ActorId, Guid MatchId);

public sealed class ListPendingApplicationsHandler(IMatchRequestQueries requests, IPlayerStatsQueries stats)
{
    /// <summary>404 maç yok; 403 <c>match.not_organizer</c> organizatör değil.</summary>
    public async Task<IReadOnlyList<PendingApplicationResult>> HandleAsync(
        ListPendingApplicationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        // İki komut: önce kim, sonra liste. Organizatör olmayana liste hiç okunmaz (veri önce sorulmaz, sonra saklanmaz).
        var organizerId = await requests.GetOrganizerIdAsync(query.MatchId, cancellationToken)
            ?? throw MatchQueryErrors.NotFound();

        if (organizerId != query.ActorId)
        {
            throw MatchErrors.NotOrganizer();
        }

        var applications = await requests.ListPendingApplicationsAsync(query.MatchId, cancellationToken);

        // Üçüncü komut: başvuranların sayımları, hepsi için tek SQL. Özet ve eşikler domain'de (G3, G4).
        var counts = await stats.GetAsync([.. applications.Select(a => a.PlayerId)], cancellationToken);

        return [.. applications.Select(a => a with
        {
            Stats = counts.TryGetValue(a.PlayerId, out var c) ? PlayerStats.Summarize(c.RatingCount, c.RatingAverage, c.RecentAttendance) : null,
        })];
    }
}
