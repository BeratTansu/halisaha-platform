using System.Collections.Concurrent;
using Halisaha.Application.Abstractions.Email;

namespace Halisaha.Infrastructure.Identity;

/// <summary>
/// Aynı adrese en fazla <see cref="Window"/>'da bir sıfırlama maili (Dilim 23a). Sayaç bu sürecin belleğinde (rate limiter
/// gibi): API birden çok kopya çalışırsa her kopya ayrı sayar, yeniden başlatma sıfırlar. Kabul: amaç kötüye kullanımı
/// zorlaştırmak, kesin bir sınır değil. Eski kayıtlar büyüyünce temizlenir.
/// </summary>
internal sealed class PasswordResetThrottle(TimeProvider timeProvider) : IPasswordResetThrottle
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private const int CleanupThreshold = 10_000;

    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastSent = new(StringComparer.Ordinal);

    public bool TryAcquire(string normalizedEmail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedEmail);
        var now = timeProvider.GetUtcNow();

        if (_lastSent.Count > CleanupThreshold)
        {
            foreach (var (key, sentAt) in _lastSent)
            {
                if (now - sentAt >= Window)
                {
                    _lastSent.TryRemove(key, out _);
                }
            }
        }

        while (true)
        {
            if (_lastSent.TryGetValue(normalizedEmail, out var last))
            {
                if (now - last < Window)
                {
                    return false;
                }

                // Aynı anda gelen iki istekten yalnızca biri eski değeri yenisiyle değiştirebilir.
                if (_lastSent.TryUpdate(normalizedEmail, now, last))
                {
                    return true;
                }
            }
            else if (_lastSent.TryAdd(normalizedEmail, now))
            {
                return true;
            }
        }
    }
}
