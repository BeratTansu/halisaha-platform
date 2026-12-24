namespace Halisaha.Domain.Entities;

/// <summary>
/// Bir oyuncunun uygulaması mesajları en son ne zaman aldı (Dilim 33, iki gri tik). Kişi başına tek an: ondan önce ona gönderilen her mesaj,
/// hangi sohbette olursa olsun cihazına ulaşmıştır. Anın kendisi kimseye gösterilmez ("son görülme" değildir), yalnızca "ulaştı mı" sorulur.
/// </summary>
public class ChatDelivery
{
    public Guid UserId { get; private set; }

    public DateTimeOffset UpTo { get; private set; }

    private ChatDelivery() { } // EF Core
}
