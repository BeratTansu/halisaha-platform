using Halisaha.Application.Abstractions.Identity;

namespace Halisaha.Application.Abstractions.Email;

/// <summary>
/// Sıfırlama bağlantısını mail olarak sıraya koyar (Dilim 23a). Beklemez: gönderim arka planda (Infrastructure'daki kuyruk),
/// böylece isteğin cevabı ve süresi mailin gidip gitmediğinden bağımsızdır. Bağlantının adresi ve metin Infrastructure'da.
/// </summary>
public interface IPasswordResetMailer
{
    void Send(PasswordResetTicket ticket);
}
