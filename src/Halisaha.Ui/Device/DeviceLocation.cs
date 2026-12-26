using Microsoft.JSInterop;

namespace Halisaha.Web.Device;

/// <summary>Konum cevabı; <see cref="Reason"/> "denied", "unavailable", "timeout" ya da "unsupported".</summary>
public sealed record DeviceLocationResult(bool Ok, double Latitude, double Longitude, string? Reason);

/// <summary>Cihazın konumu; izin penceresi ilk çağrıda açılır.</summary>
public interface IDeviceLocation
{
    Task<DeviceLocationResult> CurrentAsync();
}

/// <summary>wwwroot/js/location.js.</summary>
public sealed class BrowserLocation(IJSRuntime js) : IDeviceLocation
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
