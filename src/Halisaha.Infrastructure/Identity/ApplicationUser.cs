using Microsoft.AspNetCore.Identity;

namespace Halisaha.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    // required: set edilmeyi unutmak derleme hatası olur; aksi halde 0001-01-01 sessizce kaydedilirdi.
    // Değeri Register handler'ı TimeProvider ile verir. Şema değişikliği değildir (kolon zaten NOT NULL).
    public required DateTimeOffset CreatedAt { get; set; }

    // G2 (Dilim 14): "telefonumu kadroma göster". Varsayılan kapalı; mevcut kullanıcılar da kapalı başlar (migration).
    // PhoneNumber Identity'nin kendi alanı; ikisi birlikte yazılır (IContactSettingsStore).
    public bool ShowPhoneOnRoster { get; set; }
}
