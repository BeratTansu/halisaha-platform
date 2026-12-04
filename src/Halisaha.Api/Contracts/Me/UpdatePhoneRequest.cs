using Halisaha.Application.Commands.Me;

namespace Halisaha.Api.Contracts.Me;

/// <summary>
/// <c>PUT /api/me/phone</c> gövdesi: <c>{ phoneNumber, showOnRoster }</c>. Kimin olduğu token'dan; adreste ve gövdede kimlik yok.
/// </summary>
public sealed record UpdatePhoneRequest(string? PhoneNumber, bool? ShowOnRoster)
{
    public UpdatePhoneCommand ToCommand(Guid actorId) => new(actorId, PhoneNumber, ShowOnRoster);

    // Kişisel veri ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"HasPhoneNumber = {PhoneNumber is not null}, ShowOnRoster = {ShowOnRoster}");
        return true;
    }
}
