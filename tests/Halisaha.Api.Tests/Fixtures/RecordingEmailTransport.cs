using System.Collections.Concurrent;
using Halisaha.Infrastructure.Email;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// Testlerin posta kutusu (Dilim 23a): gönderilen mailleri kaydeder, SMTP'ye gitmez. Host paylaşıldığı için testler kendi
/// benzersiz adreslerine gelenlere bakar. Gönderim arka planda olduğu için mail cevaptan biraz sonra gelir:
/// <see cref="WaitForAsync"/>.
/// </summary>
public sealed class RecordingEmailTransport : IEmailTransport
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public IReadOnlyList<EmailMessage> SentTo(string address) =>
        [.. _sent.Where(m => string.Equals(m.To, address, StringComparison.OrdinalIgnoreCase))];

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }

    /// <summary>Bu adrese <paramref name="count"/> mail gelene kadar bekler (en çok 5 sn), gelenleri döner.</summary>
    public async Task<IReadOnlyList<EmailMessage>> WaitForAsync(string address, int count = 1)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (SentTo(address).Count < count && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        return SentTo(address);
    }

    /// <summary>
    /// Bu adrese hiç mail gelmediğini söyler: arka plan göndericisine bir süre tanır (gönderim kuyruktan sırayla yapılır;
    /// önce gelen her istek bu sürede gönderilmiş olur).
    /// </summary>
    public async Task<bool> NothingArrivesAsync(string address)
    {
        await Task.Delay(300);
        return SentTo(address).Count == 0;
    }
}
