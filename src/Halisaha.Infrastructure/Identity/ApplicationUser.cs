using Microsoft.AspNetCore.Identity;

namespace Halisaha.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    // required: set edilmeyi unutmak derleme hatası olur; aksi halde 0001-01-01 sessizce kaydedilirdi.
    // Değeri Register handler'ı TimeProvider ile verir. Şema değişikliği değildir (kolon zaten NOT NULL).
    public required DateTimeOffset CreatedAt { get; set; }

    // Karar 30-4 (Dilim 25): "18 yaşından büyüğüm" onayının anı. Doğum tarihi saklanmaz; bu tek tarih beyanın kanıtı.
    // Bu kolondan önce açılmış hesaplarda (yalnızca geliştirme hesapları) boş; onay verilmiş gibi doldurulmaz. Admin'de de boş.
    public DateTimeOffset? AdultConfirmedAt { get; set; }

    // G2 (Dilim 14): "telefonumu kadroma göster". Varsayılan kapalı; mevcut kullanıcılar da kapalı başlar (migration).
    // PhoneNumber Identity'nin kendi alanı; ikisi birlikte yazılır (IContactSettingsStore).
    public bool ShowPhoneOnRoster { get; set; }

    /// <summary>
    /// Başkalarına görünen kısa ad (G1, "Ad S."), veritabanının hesapladığı kolon (Dilim 17). Formül tek yerde
    /// (<c>ApplicationUserConfiguration</c>): önceden dokuz sorguda ayrı ayrı yazılıydı. Soyadı boşsa yalnızca ad: silinmiş
    /// hesap "Silinmiş oyuncu" görünür, "Silinmiş oyuncu ." değil. Uygulama yazmaz.
    /// </summary>
    public string ShortName { get; private set; } = string.Empty;
}
