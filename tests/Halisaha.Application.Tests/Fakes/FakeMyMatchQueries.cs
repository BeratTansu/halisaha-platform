using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeMyMatchQueries : IMyMatchQueries
{
    public List<MyMatchRow> Upcoming { get; } = [];
    public List<MyMatchRow> Past { get; } = [];

    /// <summary>Hangi liste, kimin için, hangi saatle, hangi aralıkla istendi.</summary>
    public (string List, Guid PlayerId, DateTimeOffset Now, int Skip, int Take)? Received { get; private set; }

    public Task<IReadOnlyList<MyMatchRow>> ListUpcomingAsync(Guid playerId, DateTimeOffset now, int skip, int take, CancellationToken cancellationToken) =>
        Serve("upcoming", Upcoming, playerId, now, skip, take);

    public Task<IReadOnlyList<MyMatchRow>> ListPastAsync(Guid playerId, DateTimeOffset now, int skip, int take, CancellationToken cancellationToken) =>
        Serve("past", Past, playerId, now, skip, take);

    private Task<IReadOnlyList<MyMatchRow>> Serve(string list, List<MyMatchRow> rows, Guid playerId, DateTimeOffset now, int skip, int take)
    {
        Received = (list, playerId, now, skip, take);
        return Task.FromResult<IReadOnlyList<MyMatchRow>>([.. rows.Skip(skip).Take(take)]);
    }
}
