using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Parti 2: askı deposunun bellek içi sahtesi.</summary>
public sealed class FakeSuspensionStore(CallLog log, FakeUnitOfWork unitOfWork) : ISuspensionStore
{
    public FakeSuspensionStore() : this(new CallLog(), new FakeUnitOfWork(new CallLog()))
    {
    }

    public Dictionary<Guid, SuspensionSubject> Subjects { get; } = [];
    public List<Suspension> Added { get; } = [];

    public Task<SuspensionSubject?> GetSubjectAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Subjects.GetValueOrDefault(userId));

    public void Add(Suspension suspension)
    {
        log.Record(unitOfWork.InTransaction ? "suspensions.add (in transaction)" : "suspensions.add (OUTSIDE transaction)");
        Added.Add(suspension);
    }
}
