using Halisaha.Application.Abstractions.Email;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Her adres bir kez geçer (gerçek sınırın penceresi içinde gibi); <see cref="Asked"/> sorulan anahtarlar.</summary>
public sealed class FakePasswordResetThrottle(CallLog log) : IPasswordResetThrottle
{
    public List<string> Asked { get; } = [];

    public bool TryAcquire(string normalizedEmail)
    {
        log.Record("throttle.acquire");
        var first = !Asked.Contains(normalizedEmail);
        Asked.Add(normalizedEmail);
        return first;
    }
}
