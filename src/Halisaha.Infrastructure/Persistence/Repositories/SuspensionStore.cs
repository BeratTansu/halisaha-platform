using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="ISuspensionStore"/>
internal sealed class SuspensionStore(HalisahaDbContext context) : ISuspensionStore
{
    public Task<SuspensionSubject?> GetSubjectAsync(Guid userId, CancellationToken cancellationToken) =>
        (from profile in context.PlayerProfiles
         join user in context.Users on profile.UserId equals user.Id
         where profile.UserId == userId
         select new SuspensionSubject(
             profile.UserId,
             user.FirstName + " " + user.LastName,
             profile.DeletedAt != null,
             profile.SuspendedAt != null,
             context.Reports.Count(r => r.ReportedId == userId && r.ReviewedAt == null)))
        .SingleOrDefaultAsync(cancellationToken);

    public Task<Application.Abstractions.Email.SuspensionContact?> GetContactAsync(Guid userId, CancellationToken cancellationToken) =>
        context.Users
            .Where(u => u.Id == userId && u.Email != null)
            .Select(u => new Application.Abstractions.Email.SuspensionContact(u.Email!, u.FirstName))
            .SingleOrDefaultAsync(cancellationToken);

    public void Add(Suspension suspension) => context.Suspensions.Add(suspension);

    public Task<Suspension?> GetActiveAsync(Guid userId, CancellationToken cancellationToken) =>
        context.Suspensions.SingleOrDefaultAsync(s => s.UserId == userId && s.LiftedAt == null, cancellationToken);

    public async Task<IReadOnlyList<Application.Queries.Admin.ActiveSuspensionResult>> ListActiveAsync(int take, CancellationToken cancellationToken) =>
        await (from suspension in context.Suspensions
               where suspension.LiftedAt == null
               join user in context.Users on suspension.UserId equals user.Id
               from admin in context.Users.Where(u => u.Id == suspension.SuspendedById).DefaultIfEmpty()
               orderby suspension.SuspendedAt descending, suspension.Id
               select new Application.Queries.Admin.ActiveSuspensionResult(
                   suspension.UserId,
                   user.FirstName + " " + user.LastName,
                   suspension.SuspendedAt,
                   admin != null ? admin.FirstName + " " + admin.LastName : null,
                   suspension.Note,
                   suspension.ReportIds.Length))
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<int> DeleteLiftedBeforeAsync(DateTimeOffset liftedBefore, CancellationToken cancellationToken) =>
        context.Suspensions.Where(s => s.LiftedAt < liftedBefore).ExecuteDeleteAsync(cancellationToken);
}
