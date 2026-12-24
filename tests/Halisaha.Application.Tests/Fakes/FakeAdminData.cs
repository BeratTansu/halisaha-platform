using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Admin;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>İşlem kaydı (Dilim 36b): transaction dışında yazan bir handler testi düşürür.</summary>
public sealed class FakeAdminActionLog(FakeUnitOfWork? unitOfWork = null) : IAdminActionLog
{
    public FakeAdminActionLog() : this(null)
    {
    }

    public List<AdminAction> Added { get; } = [];
    public DateTimeOffset? DeletedBefore { get; private set; }

    public void Add(AdminAction action)
    {
        Assert.True(unitOfWork?.InTransaction ?? true, "The action was recorded outside the transaction.");
        Added.Add(action);
    }

    public Task<(IReadOnlyList<AdminActionResult> Items, int Total)> ListAsync(
        AdminActionGroup? group, int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult<(IReadOnlyList<AdminActionResult>, int)>(([], 0));

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        DeletedBefore = cutoff;
        return Task.FromResult(1);
    }
}

/// <summary>Saha önerileri (Dilim 36c), bellekte.</summary>
public sealed class FakeVenueSuggestionStore : IVenueSuggestionStore
{
    public List<VenueSuggestion> Stored { get; } = [];
    public bool Listed { get; set; }
    public DateTimeOffset? DeletedBefore { get; private set; }

    public void Add(VenueSuggestion suggestion) => Stored.Add(suggestion);

    public Task<VenueSuggestion?> GetForUpdateAsync(Guid suggestionId, CancellationToken cancellationToken) =>
        Task.FromResult(Stored.SingleOrDefault(s => s.Id == suggestionId));

    public Task<int> CountPendingOfAsync(Guid playerId, CancellationToken cancellationToken) =>
        Task.FromResult(Stored.Count(s => s.SuggestedById == playerId && s.Status == VenueSuggestionStatus.Pending));

    public Task<bool> IsListedAsync(int districtId, string name, CancellationToken cancellationToken) => Task.FromResult(Listed);

    public Task<bool> HasPendingAsync(Guid playerId, int districtId, string name, CancellationToken cancellationToken) =>
        Task.FromResult(Stored.Any(s => s.SuggestedById == playerId && s.DistrictId == districtId && s.Name == name));

    public Task<IReadOnlyList<VenueSuggestionResult>> ListOfAsync(Guid playerId, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<VenueSuggestionResult>>([]);

    public Task<IReadOnlyList<VenueSuggestionResult>> ListAsync(bool pendingOnly, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<VenueSuggestionResult>>([]);

    public Task<VenueSuggestionResult?> GetAsync(Guid suggestionId, CancellationToken cancellationToken) =>
        Task.FromResult<VenueSuggestionResult?>(null);

    public Task<int> DeleteDecidedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        DeletedBefore = cutoff;
        return Task.FromResult(2);
    }
}
