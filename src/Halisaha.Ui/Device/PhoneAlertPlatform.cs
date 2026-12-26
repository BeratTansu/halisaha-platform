namespace Halisaha.Web.Device;

/// <summary>Telefonun ayarlarında ayrı ayrı kapatılabilen bildirim türleri. Adı ve sesi <c>AlertChannels</c>'ta (Android).</summary>
public enum PhoneAlertChannel
{
    Matches,
    Teams,
    Friends,
    Messages,
    RosterChat,
}

/// <param name="Tag">Aynı etiketli yeni bildirim eskisinin yerine geçer.</param>
/// <param name="Page">Dokununca açılacak sayfa.</param>
public sealed record PhoneAlert(string Tag, PhoneAlertChannel Channel, string Title, string Text, string Page, DateTimeOffset At)
{
    // Ad ve mesaj taşır; loglanırsa görünmesin.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Channel = {Channel}, At = {At}");
        return true;
    }
}

/// <summary>Bildirimin işletim sistemine bakan yüzü. Tarayıcıda yok; sitede bildirim özelliği hiç görünmez.</summary>
public interface IPhoneAlertPlatform
{
    /// <summary>Bu paket Firebase ayarıyla mı derlendi.</summary>
    bool IsSupported { get; }

    /// <summary>Kişi telefonunda bu uygulamanın bildirimlerine izin veriyor mu.</summary>
    bool IsAllowed { get; }

    /// <summary>Uygulama ekranda mı: ekrandayken bildirim çıkmaz, zil ve sohbet zaten yenilenir.</summary>
    bool IsAppOpen { get; }

    /// <summary>İzin penceresi. İki kez reddedilmişse Android pencereyi açmadan hayır der.</summary>
    Task<bool> AskAsync();

    /// <summary>Firebase'in bu telefona verdiği adres; alınamazsa (Google hizmetleri yok, internet yok) <c>null</c>.</summary>
    Task<string?> AddressAsync();

    /// <summary>Adresi Firebase'den siler: bildirimi kapatan kişinin telefonu Google'da da kayıtlı kalmasın.</summary>
    Task ForgetAddressAsync();

    void OpenSettings();

    /// <summary>Uygulamanın şifreli deposu; okunamıyorsa <c>null</c>.</summary>
    Task<string?> ReadAsync(string name);

    /// <summary><c>null</c> siler.</summary>
    Task WriteAsync(string name, string? value);

    void Show(PhoneAlert alert);

    /// <summary>Çıkmış bütün bildirimleri kaldırır.</summary>
    void Clear();
}
