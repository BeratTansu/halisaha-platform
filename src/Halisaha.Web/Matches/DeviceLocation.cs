using Microsoft.JSInterop;

namespace Halisaha.Web.Matches;

/// <summary>Tarayıcının konum cevabı; <see cref="Reason"/> "denied", "unavailable", "timeout" ya da "unsupported".</summary>
public sealed record DeviceLocationResult(bool Ok, double Latitude, double Longitude, string? Reason);

/// <summary>Cihaz konumu (wwwroot/js/location.js). Tarayıcı izin penceresini ilk çağrıda kendisi açar.</summary>
public sealed class DeviceLocation(IJSRuntime js)
{
    public async Task<DeviceLocationResult> CurrentAsync()
    {
        try
        {
            return await js.InvokeAsync<DeviceLocationResult>("halisahaLocation.current");
        }
        catch (JSException)
        {
            return new DeviceLocationResult(false, 0, 0, "unsupported");
        }
    }
}
