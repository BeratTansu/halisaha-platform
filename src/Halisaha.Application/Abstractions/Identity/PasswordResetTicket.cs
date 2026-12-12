using System.Text;

namespace Halisaha.Application.Abstractions.Identity;

/// <summary>
/// Bir parola sıfırlama isteğinin sonucu (Dilim 23a): kime gidecek (adres, ad) ve tek kullanımlık token. Yalnızca hesap
/// varsa üretilir; maile dönüşür ve başka hiçbir yere yazılmaz (veritabanına da: token imzalıdır, saklanmaz).
/// </summary>
public sealed record PasswordResetTicket(Guid UserId, string Email, string FirstName, string Token)
{
    // Token log'larda ve hata mesajlarında görünmez.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"UserId = {UserId}, Email = ***, FirstName = {FirstName}, Token = ***");
        return true;
    }
}
