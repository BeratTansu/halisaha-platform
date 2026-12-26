namespace Halisaha.Api.Hosting;

/// <summary>
/// <c>/.well-known/assetlinks.json</c>: "bu sitenin bağlantılarını şu imzalı uygulama açabilir". Android 12'den beri bu dosya olmadan
/// WhatsApp'taki maç bağlantısı uygulamayı değil tarayıcıyı açar. Parmak izi gizli değildir, imza anahtarının herkese açık yüzüdür.
/// </summary>
public static class AndroidAppLinks
{
    /// <summary>Virgülle ayrılmış SHA-256 parmak izleri; Play Store kendi anahtarıyla imzaladığı için ileride ikinci bir tane eklenir.</summary>
    public const string FingerprintsSetting = "Android:CertificateFingerprints";

    /// <summary>src/Halisaha.Mobile'daki ApplicationId.</summary>
    public const string PackageName = "tr.com.topculazim.app";

    public static void MapAndroidAppLinks(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var fingerprints = (app.Configuration[FingerprintsSetting] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        app.MapGet("/.well-known/assetlinks.json", () => fingerprints.Length == 0
            ? Results.NotFound()
            : Results.Json(new[]
            {
                new
                {
                    relation = new[] { "delegate_permission/common.handle_all_urls" },
                    target = new { @namespace = "android_app", package_name = PackageName, sha256_cert_fingerprints = fingerprints },
                },
            })).AllowAnonymous().ExcludeFromDescription();
    }
}
