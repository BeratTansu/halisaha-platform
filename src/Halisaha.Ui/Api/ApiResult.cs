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
    /// <summary>Dilim 26 Parti 2: askıdaki hesabın girişinde (403 <c>account.suspended</c>) itiraz adresi.</summary>
    public string? SupportEmail { get; init; }

    /// <summary>Dilim 30: <c>stats.exceeds_score</c>'da hangi takımda neyin kaç fazla olduğu.</summary>
    public IReadOnlyList<StatOverflow> Overflows { get; init; } = [];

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
            body?.Errors ?? new Dictionary<string, string[]>())
        {
            SupportEmail = body?.SupportEmail,
            Overflows = body?.Overflows ?? [],
        };
    }

    private sealed record ProblemBody(string? Code, Dictionary<string, string[]>? Errors, string? SupportEmail, List<StatOverflow>? Overflows);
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

/// <summary>
/// Veri döndüren çağrının sonucu (Dilim 13): değer, API'nin reddi ya da hiç ulaşılamaması. Sayfa üç durumu ayrı çizer:
/// liste, hata kutusu (kodun Türkçe metni), "bağlantı yok".
/// </summary>
public sealed record ApiResult<T>
    where T : class
{
    private ApiResult()
    {
    }

    public T? Value { get; private init; }

    public ApiError? Error { get; private init; }

    public bool Unreachable { get; private init; }

    public static ApiResult<T> Ok(T value) => new() { Value = value };

    public static ApiResult<T> NoConnection { get; } = new() { Unreachable = true };

    public static ApiResult<T> Failed(ApiError error) => new() { Error = error };
}

/// <summary>
/// Bütün maç çağrılarının ortak kalıbı: isteği gönder; 2xx ise gövdeyi oku, değilse ProblemDetails'i oku; ağ yoksa
/// "ulaşılamadı". 401 burada özel değil: AuthorizingHandler bir kez yeniledi, yine 401 ise oturum bitti, SessionWatcher
/// girişe götürür.
/// </summary>
public static class ApiCall
{
    public static async Task<ApiResult<T>> ReadAsync<T>(Func<CancellationToken, Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(send);
        try
        {
            using var response = await send(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return ApiResult<T>.Failed(await ApiError.ReadAsync(response, cancellationToken));
            }

            var value = await response.Content.ReadFromJsonAsync<T>(ApiJson.Options, cancellationToken)
                ?? throw new JsonException("The API answered 2xx with an empty body.");
            return ApiResult<T>.Ok(value);
        }
        catch (HttpRequestException)
        {
            return ApiResult<T>.NoConnection;
        }
    }

    /// <summary>Gövdesiz cevap bekleyen komutlar (204): başvur, geri çek, ayrıl.</summary>
    public static async Task<ApiResult> SendAsync(Func<CancellationToken, Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(send);
        try
        {
            using var response = await send(cancellationToken);
            return response.IsSuccessStatusCode ? ApiResult.Success : ApiResult.Failed(await ApiError.ReadAsync(response, cancellationToken));
        }
        catch (HttpRequestException)
        {
            return ApiResult.NoConnection;
        }
    }
}

/// <summary>API ile aynı JSON kuralları: camelCase alanlar, enum'lar metin ("Forward"), sayı olarak enum kabul edilmez.</summary>
public static class ApiJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };
}
