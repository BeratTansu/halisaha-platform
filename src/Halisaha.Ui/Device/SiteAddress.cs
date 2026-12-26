namespace Halisaha.Web.Device;

/// <summary>
/// Sitenin adresi: API de paylaşılan bağlantılar da orada. Tarayıcıda sayfanın kendi kökü; telefonda sayfalar uygulamanın içinden
/// (https://0.0.0.1) açıldığı için <c>NavigationManager</c> bunu bilemez.
/// </summary>
public sealed record SiteAddress(Uri Base)
{
    /// <param name="path">Kökten başlayan yol; baştaki eğik çizgi olsa da olmasa da.</param>
    public string Of(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return new Uri(Base, path.TrimStart('/')).ToString();
    }
}
