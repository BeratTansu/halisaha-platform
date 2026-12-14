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

    public Dictionary<Guid, Halisaha.Application.Abstractions.Email.SuspensionContact> Contacts { get; } = [];

    public Task<Halisaha.Application.Abstractions.Email.SuspensionContact?> GetContactAsync(Guid userId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "suspensions.contact (in transaction)" : "suspensions.contact (OUTSIDE transaction)");
        return Task.FromResult(Contacts.GetValueOrDefault(userId));
    }

    public void Add(Suspension suspension)
    {
        log.Record(unitOfWork.InTransaction ? "suspensions.add (in transaction)" : "suspensions.add (OUTSIDE transaction)");
        Added.Add(suspension);
    }

    public Task<Suspension?> GetActiveAsync(Guid userId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "suspensions.get_active (in transaction)" : "suspensions.get_active (OUTSIDE transaction)");
        return Task.FromResult(Added.SingleOrDefault(s => s.UserId == userId && s.IsActive));
    }

    public List<Halisaha.Application.Queries.Admin.ActiveSuspensionResult> Listed { get; } = [];
    public int? ListedTake { get; private set; }

    public Task<IReadOnlyList<Halisaha.Application.Queries.Admin.ActiveSuspensionResult>> ListActiveAsync(int take, CancellationToken cancellationToken)
    {
        ListedTake = take;
        return Task.FromResult<IReadOnlyList<Halisaha.Application.Queries.Admin.ActiveSuspensionResult>>(Listed);
    }

    public DateTimeOffset? DeletedLiftedBefore { get; private set; }

    public Task<int> DeleteLiftedBeforeAsync(DateTimeOffset liftedBefore, CancellationToken cancellationToken)
    {
        DeletedLiftedBefore = liftedBefore;
        return Task.FromResult(Added.RemoveAll(s => s.LiftedAt < liftedBefore));
    }
}
