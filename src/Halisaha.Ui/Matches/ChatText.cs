using Halisaha.Web.Api;

namespace Halisaha.Web.Matches;

/// <summary>Sohbetin Türkçesi (Dilim 32).</summary>
public static class ChatText
{
    /// <summary>Sunucudaki sınırın aynısı (<c>ChatPolicy.MaxLength</c>); eşitliğini LegalTextTests denetler.</summary>
    public const int MaxLength = 500;

    public static string Problem(bool unreachable, ApiError? error) => error?.Code switch
    {
        _ when unreachable => MatchText.Problem(unreachable, error),
        "chat.not_on_roster" => "Bu sohbeti yalnızca maçın kadrosu görür.",
        "chat.closed" => "Maçın üstünden 7 gün geçti; bu sohbet artık yalnızca okunur.",
        "chat.too_fast" => "Çok hızlı yazıyorsun. Biraz bekleyip tekrar dene.",
        "chat.too_long" => $"Mesaj en fazla {MaxLength} karakter olabilir.",
        "chat.empty" => "Bir mesaj yaz.",
        "chat.message_not_found" => "Bu mesaj artık görünmüyor.",
        "friend.not_found" => "Yalnızca arkadaşlarınla mesajlaşabilirsin.",
        _ => MatchText.Problem(unreachable, error),
    };

    public const string Deleted = "Bu mesaj silindi";

    /// <summary>Tiklerin yazısı (Dilim 33).</summary>
    public static string State(ChatMessage message, bool isRoster) => message switch
    {
        { SeenBy: > 0 } => isRoster ? $"{message.SeenBy} kişi gördü" : "Görüldü",
        { IsDelivered: true } => "Ulaştı",
        _ => "Gönderildi",
    };

    /// <summary>Gün ayracı: "Bugün", "Dün", "20 Aralık".</summary>
    public static string Day(DateOnly day, DateOnly today) => (today.DayNumber - day.DayNumber) switch
    {
        0 => "Bugün",
        1 => "Dün",
        _ => day.ToString("d MMMM", System.Globalization.CultureInfo.GetCultureInfo("tr-TR")),
    };
}
