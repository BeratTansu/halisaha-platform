using Halisaha.Web.Device;
using Halisaha.Web.Session;

namespace Halisaha.Mobile;

/// <summary>Android'in şifreli deposu (anahtarı donanımda). Yedeğe girmez: manifest'te allowBackup kapalı.</summary>
public sealed class SecureVault : IRefreshTokenVault
{
    private const string Key = "refresh_token";

    public async Task<string?> ReadAsync()
    {
        try
        {
            return await SecureStorage.Default.GetAsync(Key);
        }
        catch (Exception)
        {
            // Anahtar değişmiş (ör. ekran kilidi sıfırlandı): çözülemeyen kayıt silinir, kişi yeniden giriş yapar.
            SecureStorage.Default.Remove(Key);
            return null;
        }
    }

    public Task WriteAsync(string refreshToken) => SecureStorage.Default.SetAsync(Key, refreshToken);

    public Task ClearAsync()
    {
        SecureStorage.Default.Remove(Key);
        return Task.CompletedTask;
    }
}

public sealed class PhoneLinkSharer : ILinkSharer
{
    public async Task<ShareOutcome> ShareAsync(string url, string title)
    {
        try
        {
            await Share.Default.RequestAsync(new ShareTextRequest { Uri = url, Title = title });
            return ShareOutcome.Shared;
        }
        catch (Exception)
        {
            return ShareOutcome.Failed;
        }
    }
}

/// <summary>"Yakınımda": mahalle ölçeği yeter, tarayıcıdaki gibi 5 dakikalık konum kullanılır ve 10 saniyede vazgeçilir.</summary>
public sealed class PhoneLocation : IDeviceLocation
{
    public Task<DeviceLocationResult> CurrentAsync() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        try
        {
            if (await Permissions.RequestAsync<Permissions.LocationWhenInUse>() != PermissionStatus.Granted)
            {
                return Failed("denied");
            }

            var known = await Geolocation.Default.GetLastKnownLocationAsync();
            var location = known is not null && DateTimeOffset.UtcNow - known.Timestamp < TimeSpan.FromMinutes(5)
                ? known
                : await Geolocation.Default.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10)));
            return location is null ? Failed("timeout") : new DeviceLocationResult(true, location.Latitude, location.Longitude, null);
        }
        catch (Exception)
        {
            return Failed("unavailable"); // konum kapalı ya da telefonda yok
        }
    });

    private static DeviceLocationResult Failed(string reason) => new(false, 0, 0, reason);
}
