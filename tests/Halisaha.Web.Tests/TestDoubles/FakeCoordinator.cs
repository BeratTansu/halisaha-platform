using Halisaha.Web.Session;

namespace Halisaha.Web.Tests.TestDoubles;

/// <summary>Tarayıcıdaki yenilemenin (session.js) yerine: sonucu test belirler, kaç kez çağrıldığını sayar.</summary>
public sealed class FakeCoordinator : IRefreshCoordinator
{
    private int _calls;

    public int Calls => _calls;

    public (RefreshOutcome Outcome, AuthResponse? Response) Result { get; set; } = (RefreshOutcome.Rejected, null);

    public TaskCompletionSource? Gate { get; set; }

    public async Task<(RefreshOutcome Outcome, AuthResponse? Response)> RefreshAsync()
    {
        Interlocked.Increment(ref _calls);
        if (Gate is not null)
        {
            await Gate.Task;
        }

        return Result;
    }
}
