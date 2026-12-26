using Halisaha.Application.Abstractions.Phones;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Gerçek davranış veritabanında (PhoneAlertEndpointTests); burada yalnızca kayıtların çözülmesi için.</summary>
internal sealed class FakePhoneDevices : IPhoneDevices
{
    public Task<bool> RegisterAsync(PhoneRegistration registration, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task ForgetAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Guid?> FindOwnerAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<string>> ListAddressesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task RemoveAddressAsync(string address, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<int> DeleteEndedAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
}

internal sealed class FakePhoneSignals : IPhoneSignals
{
    public bool Enabled => false;

    public void Notify(IEnumerable<Guid> userIds)
    {
    }
}
