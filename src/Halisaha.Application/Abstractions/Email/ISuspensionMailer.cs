namespace Halisaha.Application.Abstractions.Email;

/// <summary>Askı maili: askıya alındı ya da askı kalktı (D5).</summary>
public enum SuspensionMail { Suspended = 1, Lifted = 2 }

/// <summary>Mailin gideceği kişi: hesabın e-postası ve adı (askı anında okunur).</summary>
public sealed record SuspensionContact(string Email, string FirstName)
{
    // Kişi verisi log'a düşmesin.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Email = ***");
        return true;
    }
}

/// <summary>
/// Askı mailini sıraya koyar (Dilim 26 Parti 2, D5). Beklemez: gönderim arka planda. Komut bunu transaction commit'inden SONRA çağırır:
/// geri alınan bir askı için mail gitmez. Metin Infrastructure'da; sebep yazılmaz (D4), yalnızca durum ve itiraz adresi.
/// </summary>
public interface ISuspensionMailer
{
    void Send(SuspensionContact contact, SuspensionMail mail);
}
