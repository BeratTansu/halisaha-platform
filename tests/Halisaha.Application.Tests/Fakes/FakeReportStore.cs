using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Friends;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Dilim 26: bildirim deposunun bellek içi sahtesi (DI testleri ve sıra testleri için).</summary>
public sealed class FakeReportStore : IReportStore
{
    public bool Acquainted { get; set; } = true;
    public List<Report> Reports { get; } = [];

    public Task<bool> AreAcquaintedAsync(Guid reporterId, Guid reportedId, DateTimeOffset sharedMatchSince, CancellationToken cancellationToken) =>
        Task.FromResult(Acquainted);

    public Task<bool> HasOpenReportAsync(Guid reporterId, Guid reportedId, CancellationToken cancellationToken) =>
        Task.FromResult(Reports.Any(r => r.ReporterId == reporterId && r.ReportedId == reportedId && r.ReviewedAt == null));

    public Task<int> CountSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken) =>
        Task.FromResult(Reports.Count(r => r.ReporterId == reporterId && r.CreatedAt >= since));

    public Task<IReadOnlyList<AdminReportResult>> ListAsync(bool openOnly, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AdminReportResult>>([]);

    public Task<Report?> GetAsync(Guid reportId, CancellationToken cancellationToken) =>
        Task.FromResult(Reports.SingleOrDefault(r => r.Id == reportId));

    public Task<IReadOnlyList<Report>> GetOpenAboutAsync(Guid reportedId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Report>>([.. Reports.Where(r => r.ReportedId == reportedId && r.ReviewedAt == null)]);

    public void Add(Report report) => Reports.Add(report);

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        Task.FromResult(Reports.RemoveAll(r => r.CreatedAt < cutoff));
}
