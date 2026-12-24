using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>
/// Profil hataları içinde Application'ın tespit ettikleri. Seviye/pozisyon hataları domain'de (PlayerProfile);
/// ilçenin varlığı veritabanı gerektirdiği için burada.
/// </summary>
public static class ProfileErrors
{
    // 404 değil 400: 404 "URL'deki kaynak yok" demek; istek gövdesindeki geçersiz bir referans doğrulama hatasıdır.
    /// <summary>
    /// Oyuncu profili gerektiren bir hesap işlemi (Dilim 17), profili olmayan kullanıcıdan geldi: admin ya da hesabını
    /// silmiş biri. 403: kimlik tamam, bu işin sahibi değil.
    /// </summary>
    public static DomainException Required() =>
        DomainException.Forbidden("profile.required", "Only players have a profile to change.");

    /// <summary>Dilim 37: kısa kayıtta sorulmayan pozisyon ilk başvuruda gerekir. İstemci sorar, kaydeder ve isteği yineler.</summary>
    public static DomainException PositionRequired() =>
        DomainException.Conflict("profile.position_required", "Choose your position first.");

    public static DomainException DistrictNotFound() =>
        DomainException.Validation("profile.district_not_found", "The selected district does not exist.");
}
