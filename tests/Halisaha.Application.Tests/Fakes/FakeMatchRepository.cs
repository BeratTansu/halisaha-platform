using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeMatchRepository(CallLog log, FakeUnitOfWork unitOfWork) : IMatchRepository
{
    public List<Match> Added { get; } = [];

    public void Add(Match match)
    {
        log.Record(unitOfWork.InTransaction ? "matches.add (in transaction)" : "matches.add (OUTSIDE transaction)");
        Added.Add(match);
    }
}
