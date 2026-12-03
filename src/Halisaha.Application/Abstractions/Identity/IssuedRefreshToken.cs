using System.Text;

namespace Halisaha.Application.Abstractions.Identity;

/// <summary>
/// İstemciye verilecek refresh token ve oturumun bittiği an (Dilim 11). Süre mutlaktır (Karar 11, L1): yenileme
/// oturumu uzatmaz, her yeni token ailenin aynı bitiş anını taşır. Değer yalnızca burada ve istemcide düz durur;
/// veritabanında yalnızca özeti vardır.
/// </summary>
public sealed record IssuedRefreshToken(string Value, DateTimeOffset ExpiresAt)
{
    // AccessToken ile aynı kalıp: sonuç bir gün loglanırsa geçerli bir refresh token log'a düşmesin.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Value = ***, ExpiresAt = {ExpiresAt:O}");
        return true;
    }
}
