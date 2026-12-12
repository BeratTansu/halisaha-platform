using Halisaha.Domain.Entities;

namespace Halisaha.Domain.Rules;

/// <summary>
/// The roster's order everywhere it is listed: the organizer first, then by joining time, then by player id (Dilim 22). The
/// read queries sort the same way in SQL (<c>MatchQueries</c>); the rule that arranges the pitch gives places by this order, so
/// the played lineup photographed at completion is the pitch the organizer saw.
/// The id tie-break compares the text form: PostgreSQL orders uuids byte by byte, which is the order of their hex text. Written
/// as text so the rule does not depend on how a runtime compares <see cref="Guid"/> values (SQL Server, for one, does not).
/// </summary>
public static class RosterOrder
{
    public static IReadOnlyList<MatchParticipation> Sort(IEnumerable<MatchParticipation> participations, Guid organizerId) =>
        [.. participations
            .OrderByDescending(p => p.PlayerId == organizerId)
            .ThenBy(p => p.JoinedAt)
            .ThenBy(p => p.PlayerId.ToString("D"), StringComparer.Ordinal)];
}
