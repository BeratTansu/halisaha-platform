namespace Halisaha.Web;

/// <summary>
/// Kullanıcının gördüğü ürün adı ve slogan (23 Aralık 2026). Projelerin, JWT'nin ve çerezin adı "halisaha" kalır: onlar değişirse
/// açık oturumlar ve gönderilmiş bağlantılar düşer. Sunucunun maillerdeki kopyası <c>ProductName</c>, index.html'inki elle yazılı;
/// üçünün aynı kaldığını ProductNameTests denetler.
/// </summary>
public static class Brand
{
    public const string Name = "Sahaya Gel";
    public const string Slogan = "Bir adam mı lazım? Bu akşam tamamla.";
}
