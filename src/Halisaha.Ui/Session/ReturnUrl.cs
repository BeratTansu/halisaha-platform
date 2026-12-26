namespace Halisaha.Web.Session;

/// <summary>
/// Girişten sonra dönülecek adres (Dilim 12, karar 3B). Yalnızca uygulamanın kendi sayfası kabul edilir; başka her
/// şey ana sayfaya döner. Yoksa biri <c>/login?returnUrl=https://sahte-site</c> bağlantısı hazırlar, Ahmet gerçek
/// sitede giriş yapar ve parolasını isteyen sahte sayfaya gönderilir (açık yönlendirme).
/// </summary>
public static class ReturnUrl
{
    public const string Home = "/";

    /// <summary>
    /// Kabul: <c>/</c> ile başlayan göreli yol. Ret: <c>//sahte.com</c> ve <c>/\sahte.com</c> (tarayıcılar bunları başka
    /// siteye gider sayar), tam adresler (<c>https:</c>, <c>javascript:</c>), boşluk ve kontrol karakterleri (tarayıcı
    /// sekme ve satır sonunu silip <c>/\t/sahte.com</c>'u <c>//sahte.com</c>'a çevirir).
    /// </summary>
    public static string Sanitize(string? url)
    {
        if (string.IsNullOrEmpty(url) || url[0] != '/')
        {
            return Home;
        }

        if (url.Length > 1 && (url[1] == '/' || url[1] == '\\'))
        {
            return Home;
        }

        if (url.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            return Home;
        }

        return url;
    }
}
