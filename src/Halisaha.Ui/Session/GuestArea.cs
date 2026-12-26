using System.Text.Json;
using Microsoft.JSInterop;

namespace Halisaha.Web.Session;

public sealed record GuestDistrict(int Id, string Name);

/// <summary>
/// Misafirin seçtiği ilçe: profili olmadığı için yalnızca kendi cihazında durur, sunucuya kaydedilmez. Depo kapalıysa (gizli sekme) ya da
/// içi bozuksa ilçe uygulama açık kaldıkça hatırlanır, sonra yeniden sorulur.
/// </summary>
public sealed class GuestArea(IJSRuntime js)
{
    private const string Key = "halisaha.guestDistrict";
    private GuestDistrict? current;

    public async Task<GuestDistrict?> ReadAsync()
    {
        if (current is not null)
        {
            return current;
        }

        try
        {
            var stored = await js.InvokeAsync<string?>("localStorage.getItem", Key);
            current = stored is null ? null : JsonSerializer.Deserialize<GuestDistrict>(stored);
            return current is { Id: > 0, Name.Length: > 0 } ? current : current = null;
        }
        catch (Exception exception) when (exception is JSException or JsonException)
        {
            return null;
        }
    }

    public async Task SaveAsync(GuestDistrict district)
    {
        current = district;
        try
        {
            await js.InvokeVoidAsync("localStorage.setItem", Key, JsonSerializer.Serialize(district));
        }
        catch (JSException)
        {
            // Depo kapalı: seçim yalnızca bellekte.
        }
    }
}
