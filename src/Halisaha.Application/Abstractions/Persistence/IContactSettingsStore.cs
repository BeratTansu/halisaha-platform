namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Kullanıcının iletişim ayarları (Dilim 14, G2): telefon numarası ve "telefonumu kadroma göster". Numara Identity
/// kullanıcısında durur (kayıtta zaten alınıyordu); anahtar onun yanında.
/// </summary>
public interface IContactSettingsStore
{
    /// <summary>
    /// İkisini birlikte, tek SQL komutunda yazar (yarım kalmış "numara yok ama göster açık" hâli oluşamaz). Kullanıcı yoksa
    /// <c>false</c>.
    /// </summary>
    Task<bool> UpdatePhoneAsync(Guid userId, string? phoneNumber, bool showOnRoster, CancellationToken cancellationToken);
}
