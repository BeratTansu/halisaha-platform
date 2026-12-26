using Halisaha.Web.Device;

namespace Halisaha.Web.Tests.TestDoubles;

/// <summary>Telefonun bildirim tarafının yerine: izin, Firebase adresi, depo ve ekrana çıkanlar.</summary>
public sealed class FakePhone : IPhoneAlertPlatform
{
    public Dictionary<string, string> Store { get; } = [];

    public List<PhoneAlert> Shown { get; } = [];

    public int Cleared { get; private set; }

    public int SettingsOpened { get; private set; }

    /// <summary>İzin penceresinde kişinin cevabı.</summary>
    public bool WillAllow { get; set; } = true;

    public string? Address { get; set; } = "adres-1";

    public bool IsSupported { get; set; } = true;

    public bool IsAllowed { get; set; }

    public bool IsAppOpen { get; set; }

    public Task<bool> AskAsync() => Task.FromResult(IsAllowed = WillAllow);

    public Task<string?> AddressAsync() => Task.FromResult(Address);

    public Task ForgetAddressAsync()
    {
        Address = null;
        return Task.CompletedTask;
    }

    public void OpenSettings() => SettingsOpened++;

    public Task<string?> ReadAsync(string name) => Task.FromResult(Store.GetValueOrDefault(name));

    public Task WriteAsync(string name, string? value)
    {
        if (value is null)
        {
            Store.Remove(name);
        }
        else
        {
            Store[name] = value;
        }

        return Task.CompletedTask;
    }

    public void Show(PhoneAlert alert) => Shown.Add(alert);

    public void Clear()
    {
        Shown.Clear();
        Cleared++;
    }
}
