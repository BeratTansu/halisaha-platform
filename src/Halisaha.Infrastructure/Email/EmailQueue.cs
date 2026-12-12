using System.Threading.Channels;

namespace Halisaha.Infrastructure.Email;

/// <summary>
/// Gönderilecek mailler için bellek içi kuyruk (Dilim 23a). İsteği işleyen kod mail sırasına koyar ve hemen döner;
/// <see cref="EmailDispatchService"/> arka planda gönderir. İki kazanç: cevap SMTP'yi beklemez, ve "şifremi unuttum"da
/// cevap süresi hesabın var olup olmadığını ele vermez (hesap varsa da yoksa da cevap aynı anda döner).
/// Kabul edilen sınır: kuyruk bellekte, uygulama kapanırsa bekleyen mailler kaybolur (kullanıcı yeniden ister). Kalıcı
/// kuyruk (outbox tablosu) v2.
/// </summary>
internal sealed class EmailQueue
{
    public const int Capacity = 500;

    private readonly Channel<EmailMessage> _channel = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(Capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });

    /// <summary>Kuyruk doluysa <c>false</c> (mail gönderilmez; çağıran log'a yazar). Hiç beklemez.</summary>
    public bool TryEnqueue(EmailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return _channel.Writer.TryWrite(message);
    }

    public IAsyncEnumerable<EmailMessage> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}
