using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Admin;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="IAdminActionLog"/>
internal sealed class AdminActionLog(HalisahaDbContext context) : IAdminActionLog
{
    public void Add(AdminAction action) => context.AdminActions.Add(action);

    public async Task<(IReadOnlyList<AdminActionResult> Items, int Total)> ListAsync(
        AdminActionGroup? group, int skip, int take, CancellationToken cancellationToken)
    {
        IQueryable<AdminAction> actions = context.AdminActions;
        if (group is { } only)
        {
            var types = AdminActionGroups.TypesOf(only);
            actions = actions.Where(a => types.Contains(a.Type));
        }

        var total = await actions.CountAsync(cancellationToken);
        var items = await (from action in actions
                           join admin in context.Users on action.AdminId equals admin.Id
                           from member in context.Users.Where(u => u.Id == action.UserId).DefaultIfEmpty()
                           orderby action.CreatedAt descending, action.Id
                           select new AdminActionResult(
                               action.Id,
                               action.CreatedAt,
                               action.Type,
                               admin.FirstName + " " + admin.LastName,
                               action.VenueId,
                               action.Venue != null ? action.Venue.Name : null,
                               action.UserId,
                               member != null ? (member.FirstName + " " + member.LastName).Trim() : null,
                               action.Detail))
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        context.AdminActions.Where(a => a.CreatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
}
