using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeAccountStore(CallLog log, FakeUnitOfWork unitOfWork) : IAccountStore
{
    public bool UserExists { get; set; } = true;

    public (Guid UserId, string FirstName, string LastName)? Name { get; private set; }

    public Task<bool> UpdateNameAsync(Guid userId, string firstName, string lastName, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "accounts.update_name (in transaction)" : "accounts.update_name (OUTSIDE transaction)");
        Name = (userId, firstName, lastName);
        return Task.FromResult(UserExists);
    }
}
