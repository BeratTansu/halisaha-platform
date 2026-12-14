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

    public void Add(Suspension suspension) => context.Suspensions.Add(suspension);
}
