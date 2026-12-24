using Halisaha.Web.Session;

namespace Halisaha.Web.Tests.TestDoubles;

public sealed class FakeLiveConnection : ILiveConnection
{
    public bool IsOpen { get; private set; } = true;

    public bool Started { get; private set; }

    public bool Woken { get; private set; }

    public event Action<ChatSignal>? ChatChanged;

    public event Action? Opened;

    public void Start() => Started = true;

    public void Wake() => Woken = true;

    public void Ring(ChatSignal signal) => ChatChanged?.Invoke(signal);

    public void Reopen() => Opened?.Invoke();
}
