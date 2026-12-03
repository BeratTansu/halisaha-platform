using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Application.Queries.Requests;

/// <summary>Organizatörün göreceği bir başvuru: kim (yalnızca "Ad S."), ne oynar, ne zaman başvurdu.</summary>
public sealed record PendingApplicationResult(
    Guid RequestId,
    string PlayerDisplayName,
    Position Position,
    int SkillLevel,
    DateTimeOffset AppliedAt);

/// <summary>Kullanıcıya özel: yalnızca maçın organizatörü görür, bu yüzden ActorId taşır (token'dan).</summary>
public sealed record ListPendingApplicationsQuery(Guid ActorId, Guid MatchId);

public sealed class ListPendingApplicationsHandler(IMatchRequestQueries requests)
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

        return await requests.ListPendingApplicationsAsync(query.MatchId, cancellationToken);
    }
}
