using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeMatchRepository(CallLog log, FakeUnitOfWork unitOfWork) : IMatchRepository
{
    public List<Match> Added { get; } = [];

    /// <summary><see cref="GetForUpdateAsync"/>'in döndüreceği maç; <c>null</c> = yok.</summary>
    public Match? Stored { get; set; }

    public void Add(Match match)
    {
        log.Record(unitOfWork.InTransaction ? "matches.add (in transaction)" : "matches.add (OUTSIDE transaction)");
        Added.Add(match);
    }

    public Task<Match?> GetWithRosterAsync(Guid matchId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "matches.read (in transaction)" : "matches.read (OUTSIDE transaction)");
        return Task.FromResult(Stored?.Id == matchId ? Stored : null);
    }

    public Task<Match?> GetForUpdateAsync(Guid matchId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "matches.lock (in transaction)" : "matches.lock (OUTSIDE transaction)");
        return Task.FromResult(Stored?.Id == matchId ? Stored : null);
    }
}
