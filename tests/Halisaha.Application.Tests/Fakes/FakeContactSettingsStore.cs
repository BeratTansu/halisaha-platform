using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeContactSettingsStore : IContactSettingsStore
{
    public bool UserExists { get; set; } = true;

    public (Guid UserId, string? PhoneNumber, bool ShowOnRoster)? Received { get; private set; }

    public Task<bool> UpdatePhoneAsync(Guid userId, string? phoneNumber, bool showOnRoster, CancellationToken cancellationToken)
    {
        Received = (userId, phoneNumber, showOnRoster);
        return Task.FromResult(UserExists);
    }
}
