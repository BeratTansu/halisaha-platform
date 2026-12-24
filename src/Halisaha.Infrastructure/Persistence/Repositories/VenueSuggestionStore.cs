using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="IVenueSuggestionStore"/>
internal sealed class VenueSuggestionStore(HalisahaDbContext context) : IVenueSuggestionStore
{
    public void Add(VenueSuggestion suggestion) => context.VenueSuggestions.Add(suggestion);

    // Önce kilit, sonra okuma (MatchRepository'deki sıra): beklemeden sonra okunan satır günceldir.
    public async Task<VenueSuggestion?> GetForUpdateAsync(Guid suggestionId, CancellationToken cancellationToken)
    {
        _ = await context.Database
            .SqlQuery<int>($"SELECT 1 AS \"Value\" FROM \"VenueSuggestions\" WHERE \"Id\" = {suggestionId} FOR NO KEY UPDATE")
            .ToListAsync(cancellationToken);
        return await context.VenueSuggestions.SingleOrDefaultAsync(s => s.Id == suggestionId, cancellationToken);
    }

    public Task<int> CountPendingOfAsync(Guid playerId, CancellationToken cancellationToken) =>
        PendingOf(playerId).CountAsync(cancellationToken);

    public Task<bool> IsListedAsync(int districtId, string name, CancellationToken cancellationToken)
    {
        var folded = SearchText.Fold(name.Trim());
        return context.Venues.AnyAsync(
            v => v.IsActive && v.DistrictId == districtId && SearchText.Translate(v.Name, SearchText.From, SearchText.To).ToLower() == folded,
            cancellationToken);
    }

    public Task<bool> HasPendingAsync(Guid playerId, int districtId, string name, CancellationToken cancellationToken)
    {
        var folded = SearchText.Fold(name.Trim());
        return PendingOf(playerId).AnyAsync(
            s => s.DistrictId == districtId && SearchText.Translate(s.Name, SearchText.From, SearchText.To).ToLower() == folded,
            cancellationToken);
    }

    public async Task<IReadOnlyList<VenueSuggestionResult>> ListOfAsync(Guid playerId, int take, CancellationToken cancellationToken) =>
        await Project(context.VenueSuggestions
                .Where(s => s.SuggestedById == playerId)
                .OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id)
                .Take(take))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<VenueSuggestionResult>> ListAsync(bool pendingOnly, int take, CancellationToken cancellationToken) =>
        await Project((pendingOnly
                ? context.VenueSuggestions.Where(s => s.Status == VenueSuggestionStatus.Pending).OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
                : context.VenueSuggestions.OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id))
                .Take(take))
            .ToListAsync(cancellationToken);

    public Task<VenueSuggestionResult?> GetAsync(Guid suggestionId, CancellationToken cancellationToken) =>
        Project(context.VenueSuggestions.Where(s => s.Id == suggestionId)).SingleOrDefaultAsync(cancellationToken)!;

    public Task<int> DeleteDecidedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        context.VenueSuggestions.Where(s => s.DecidedAt < cutoff).ExecuteDeleteAsync(cancellationToken);

    private IQueryable<VenueSuggestion> PendingOf(Guid playerId) =>
        context.VenueSuggestions.Where(s => s.SuggestedById == playerId && s.Status == VenueSuggestionStatus.Pending);

    private IQueryable<VenueSuggestionResult> Project(IQueryable<VenueSuggestion> suggestions) =>
        suggestions.Select(s => new VenueSuggestionResult(
            s.Id,
            s.Name,
            new LocationSummary(s.District!.Id, s.District.Name),
            new LocationSummary(s.District.Province!.Id, s.District.Province.Name),
            s.Note,
            s.Status,
            s.CreatedAt,
            s.DecidedAt,
            s.VenueId,
            s.SuggestedById,
            context.Users.Where(u => u.Id == s.SuggestedById).Select(u => u.FirstName + " " + u.LastName).FirstOrDefault()));
}
