namespace Halisaha.Application.Abstractions.Phones;

/// <summary>
/// Bildirim isteyen telefonlar. Telefon bir <b>oturuma</b> bağlıdır, kullanıcıya değil: çıkış, parola değişikliği, askı ve hesap silme oturumu
/// bitirince o telefona bir şey gitmez, telefon da bir şey okuyamaz; bunları ayrıca hatırlamak gerekmez.
/// </summary>
public interface IPhoneDevices
{
    /// <summary>
    /// Telefonu oturumuna yazar; aynı oturumun, adresin ya da anahtarın eski kaydının yerine geçer. Oturum bitmişse ya da refresh token
    /// kullanılmışsa <c>false</c> ve hiçbir şey yazılmaz: çalınmış eski bir token'la başkasının bildirimleri dinlenemesin.
    /// </summary>
    Task<bool> RegisterAsync(PhoneRegistration registration, CancellationToken cancellationToken);

    /// <summary>Anahtarın telefonu; yoksa sessiz.</summary>
    Task ForgetAsync(string key, CancellationToken cancellationToken);

    /// <summary>Anahtarın sahibi: oturumu açık, hesabı etkin oyuncu. Yoksa <c>null</c>.</summary>
    Task<Guid?> FindOwnerAsync(string key, CancellationToken cancellationToken);

    /// <summary>Bu kişilerin oturumu açık telefonlarının Firebase adresleri.</summary>
    Task<IReadOnlyList<string>> ListAddressesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>Firebase "böyle bir telefon yok" dedi (uygulama silinmiş).</summary>
    Task RemoveAddressAsync(string address, CancellationToken cancellationToken);

    /// <summary>Oturumu bitmiş telefonların satırları.</summary>
    Task<int> DeleteEndedAsync(CancellationToken cancellationToken);
}

/// <param name="RefreshToken">Telefonun oturumunun kanıtı; tüketilmez.</param>
/// <param name="Address">Firebase'in telefona verdiği adres.</param>
/// <param name="Key">Telefonun ürettiği rastgele değer: bildirimlerini bununla okur. Sunucuda yalnızca özeti durur.</param>
public sealed record PhoneRegistration(string RefreshToken, string Address, string Key)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("RefreshToken = ***, Address = ***, Key = ***");
        return true;
    }
}

/// <summary>
/// "Sende yeni bir şey var" sinyali. İçerik taşımaz: sinyal Google'dan geçer, ad ve metin geçmesin; telefon içeriği bizden okur.
/// Kayıttan (commit) sonra çağrılır, beklemez ve hata vermez.
/// </summary>
public interface IPhoneSignals
{
    /// <summary>Sunucuda Firebase ayarı var mı.</summary>
    bool Enabled { get; }

    void Notify(IEnumerable<Guid> userIds);
}
