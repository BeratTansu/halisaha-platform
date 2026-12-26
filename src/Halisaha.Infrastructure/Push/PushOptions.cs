using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Halisaha.Infrastructure.Push;

/// <summary>Telefon bildirimi ayarı. Boşsa özellik kapalı: uygulama telefon kaydetmez, sinyal gitmez.</summary>
public sealed class PushOptions
{
    public const string SectionName = "Push";

    /// <summary>Firebase'in hizmet hesabı dosyası (JSON), Base64 olarak: çok satırlı anahtar .env'e tek satır girsin. Gizlidir.</summary>
    public string ServiceAccount { get; set; } = "";

    public bool IsEmpty => string.IsNullOrWhiteSpace(ServiceAccount);
}

/// <summary>Hizmet hesabı dosyasından gerekenler.</summary>
internal sealed record FirebaseAccount(
    [property: JsonPropertyName("project_id")] string ProjectId,
    [property: JsonPropertyName("client_email")] string ClientEmail,
    [property: JsonPropertyName("private_key")] string PrivateKey)
{
    // Kayda geçerse anahtar görünmesin.
    public override string ToString() => $"FirebaseAccount {{ ProjectId = {ProjectId} }}";

    /// <summary>Bozuk ayar uygulama açılırken anlaşılsın: <c>null</c> dönerse açılış durur.</summary>
    public static FirebaseAccount? TryParse(string base64)
    {
        try
        {
            var account = JsonSerializer.Deserialize<FirebaseAccount>(Encoding.UTF8.GetString(Convert.FromBase64String(base64.Trim())));
            if (account is not { ProjectId.Length: > 0, ClientEmail.Length: > 0, PrivateKey.Length: > 0 })
            {
                return null;
            }

            using var rsa = RSA.Create();
            rsa.ImportFromPem(account.PrivateKey);
            return account;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentException or CryptographicException)
        {
            return null;
        }
    }
}
