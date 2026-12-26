namespace Halisaha.Web.Layout;

/// <summary>Misafire giriş isteyen sekmenin söylediği: ne için giriş gerekiyor.</summary>
public sealed record GuestGateText(string Title, string Text);

/// <summary>
/// Giriş yapmamış kişi uygulamanın içinde gezer; hangi sayfada ne göreceği tek yerde. Yalnızca arayüz: veriyi API korur. Burada adı
/// geçmeyen her sayfa kapalıdır ve giriş ekranına gider: yeni bir sayfa unutulursa açık kalmaz.
/// </summary>
public static class GuestPages
{
    /// <summary>Misafire de içeriğiyle açılanlar: Ana sayfa, Maç bul ve maçın kendisi (altındaki sohbet, yönet, puan değil).</summary>
    public static bool IsOpen(string path) => Segments(path) switch
    {
        ["home"] or ["search"] => true,
        ["matches", var id] => Guid.TryParse(id, out _),
        _ => false,
    };

    /// <summary>Sekmelerden varılan ama giriş isteyenler: kapıda bırakmak yerine nedenini söyler; sekmeler yerinde durur.</summary>
    public static GuestGateText? GateOf(string path) => Segments(path) switch
    {
        ["matches", "new"] => new("Maç açmak için giriş yap", "Kaç kişi eksik yaz, başvurular sana gelsin. Kimin oynayacağını sen seçersin."),
        ["teams"] => new("Takımın için giriş yap", "Takımını kur, arkadaşlarını çağır, bu hafta kim geliyor gör."),
        ["me"] => new("Profilin için giriş yap", "Formanı ve mevkini seç, oynadığın maçları gör."),
        ["search", "opponents"] => new("Rakip bulmak için giriş yap", "Takımın adına maç teklif eder, saati ve sahayı anlaşırsınız."),
        ["search", "teams"] => new("Takım bulmak için giriş yap", "Oyuncu arayan takımları görür, başvurursun."),
        _ => null,
    };

    private static string[] Segments(string path) => path.Split('?', '#')[0].Trim('/').Split('/');
}
