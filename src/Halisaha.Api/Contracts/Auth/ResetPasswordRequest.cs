using Halisaha.Application.Commands.PasswordReset;

namespace Halisaha.Api.Contracts.Auth;

/// <summary>
/// <c>POST /api/auth/password/reset</c> gövdesi (Dilim 23a): <c>{ userId, token, newPassword }</c>. <c>userId</c> ve
/// <c>token</c> maildeki bağlantıdan (<c>/reset-password?user=…&amp;token=…</c>).
/// </summary>
public sealed record ResetPasswordRequest(Guid UserId, string Token, string NewPassword)
{
    public ResetPasswordCommand ToCommand() => new(UserId, Token, NewPassword);

    // Token ve parola ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"UserId = {UserId}, Token = ***, NewPassword = ***");
        return true;
    }
}
