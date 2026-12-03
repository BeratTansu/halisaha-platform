using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Halisaha.Web.Api;

/// <summary>
/// API'nin hata gövdesi (ProblemDetails): <c>code</c> makinenin okuduğu kod (auth.email_taken), <c>errors</c> alan
/// bazında doğrulama hataları (validation.failed). Arayüz sunucunun İngilizce mesajlarını göstermez; koda bakıp
/// kendi Türkçe metnini seçer.
/// </summary>
public sealed record ApiError(HttpStatusCode Status, string? Code, IReadOnlyDictionary<string, string[]> Errors)
{
    public bool HasFieldError(string field) => Errors.ContainsKey(field);

    public static async Task<ApiError> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        ProblemBody? body = null;
        try
        {
            body = await response.Content.ReadFromJsonAsync<ProblemBody>(ApiJson.Options, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            // Gövdesiz ya da JSON olmayan cevap (ör. araya giren bir proxy): yalnızca durum kodu kalır.
        }

        return new ApiError(
            response.StatusCode,
            body?.Code,
            body?.Errors ?? new Dictionary<string, string[]>());
    }

    private sealed record ProblemBody(string? Code, Dictionary<string, string[]>? Errors);
}

/// <summary>Bir API çağrısının sonucu: başarı, API'nin reddi ya da API'ye hiç ulaşılamaması.</summary>
public sealed record ApiResult
{
    private ApiResult()
    {
    }

    public bool Succeeded { get; private init; }

    /// <summary>API cevap verdi ve reddetti. Ulaşılamadıysa ya da başarılıysa null.</summary>
    public ApiError? Error { get; private init; }

    /// <summary>Ağ yok ya da sunucu kapalı: istek gitmedi, kullanıcıya "bağlantı yok" denir.</summary>
    public bool Unreachable { get; private init; }

    public static ApiResult Success { get; } = new() { Succeeded = true };

    public static ApiResult NoConnection { get; } = new() { Unreachable = true };

    public static ApiResult Failed(ApiError error) => new() { Error = error };
}

/// <summary>API ile aynı JSON kuralları: camelCase alanlar, enum'lar metin ("Forward"), sayı olarak enum kabul edilmez.</summary>
public static class ApiJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };
}
