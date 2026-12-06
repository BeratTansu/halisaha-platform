using Halisaha.Application.Commands.Me;

namespace Halisaha.Api.Contracts.Auth;

/// <summary><c>POST /api/auth/password</c> gövdesi (Dilim 17): <c>{ currentPassword, newPassword }</c>.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword)
{
    public ChangePasswordCommand ToCommand(Guid actorId, string? refreshToken) =>
        new(actorId, CurrentPassword, NewPassword, refreshToken);

    // Parolalar ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("CurrentPassword = ***, NewPassword = ***");
        return true;
    }
}
