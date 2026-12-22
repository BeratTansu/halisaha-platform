using Microsoft.AspNetCore.DataProtection;

namespace Halisaha.Api.Hosting;

/// <summary>Data Protection anahtarlarının yeri (Dilim 28). Canlıda <c>DataProtection__KeysPath</c>, kalıcı bir volume'da.</summary>
public sealed class DataProtectionKeyOptions
{
    public const string SectionName = "DataProtection";

    /// <summary>Anahtar dosyalarının klasörü, tam yol. Boşsa .NET'in varsayılan yeri (geliştirme: kullanıcı profili).</summary>
    public string? KeysPath { get; set; }
}

/// <summary>
/// Parola sıfırlama ve arkadaş davet bağlantıları bu anahtarlarla imzalanır. Varsayılan yer konteynerin içidir: her yeni sürümde
/// silinir ve Mert'in beş dakika önce aldığı bağlantı "geçersiz" olur. Klasör bu yüzden konteynerin dışında durur.
/// <para>
/// Anahtarlar dosyada şifresizdir (.NET açılışta uyarır): klasörü okuyabilen, sıfırlama bağlantısı üretebilir. Klasör yalnızca
/// uygulamanın kullanıcısına açık olmalı ve yedeğe girmemeli; kaybolursa yalnızca bekleyen bağlantılar geçersiz olur.
/// </para>
/// </summary>
internal static class PersistentKeys
{
    public static IServiceCollection AddPersistentDataProtectionKeys(
        this IServiceCollection services, IConfiguration configuration, bool required)
    {
        services.AddOptions<DataProtectionKeyOptions>()
            .BindConfiguration(DataProtectionKeyOptions.SectionName)
            .Validate(o => !required || !string.IsNullOrWhiteSpace(o.KeysPath),
                $"{DataProtectionKeyOptions.SectionName}:KeysPath is required in Production (a folder that survives a new container).")
            // Yazılamayan klasör (volume root'un, uygulama başka kullanıcı) açılışta görünsün, ilk "şifremi unuttum"da değil.
            .Validate(o => string.IsNullOrWhiteSpace(o.KeysPath) || (Path.IsPathFullyQualified(o.KeysPath) && IsWritable(o.KeysPath)),
                $"{DataProtectionKeyOptions.SectionName}:KeysPath must be a full path to a folder the application can write to.")
            .ValidateOnStart();

        var path = configuration.GetSection(DataProtectionKeyOptions.SectionName)[nameof(DataProtectionKeyOptions.KeysPath)];
        if (!string.IsNullOrWhiteSpace(path))
        {
            services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(path));
        }

        return services;
    }

    private static bool IsWritable(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            var probe = Path.Combine(path, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
