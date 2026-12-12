using Halisaha.Application.Commands.PasswordReset;

namespace Halisaha.Api.Contracts.Auth;

/// <summary><c>POST /api/auth/password/forgot</c> gövdesi (Dilim 23a): <c>{ email }</c>.</summary>
public sealed record ForgotPasswordRequest(string Email)
{
    public RequestPasswordResetCommand ToCommand() => new(Email);
}
