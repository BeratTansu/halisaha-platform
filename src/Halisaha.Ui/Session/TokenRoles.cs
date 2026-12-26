using System.Text;
using System.Text.Json;

namespace Halisaha.Web.Session;

/// <summary>
/// JWT'nin ortadaki parçasındaki (payload) <c>role</c> claim'i (Dilim 26 Parti 2). API rolü her zaman dizi yazar (<c>"role": ["Admin"]</c>);
/// tek metin de kabul edilir. Bozuk ya da rolsüz token "rol yok" demektir, hata değil.
/// </summary>
public static class TokenRoles
{
    public static bool Contains(string? token, string role)
    {
        var parts = token?.Split('.');
        if (parts is not { Length: 3 })
        {
            return false;
        }

        try
        {
            using var payload = JsonDocument.Parse(Base64UrlDecode(parts[1]));
            if (!payload.RootElement.TryGetProperty("role", out var claim))
            {
                return false;
            }

            return claim.ValueKind switch
            {
                JsonValueKind.String => claim.GetString() == role,
                JsonValueKind.Array => claim.EnumerateArray().Any(r => r.ValueKind == JsonValueKind.String && r.GetString() == role),
                _ => false,
            };
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return false;
        }
    }

    private static byte[] Base64UrlDecode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
        return Convert.FromBase64String(base64);
    }
}
