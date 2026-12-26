using Halisaha.Application.Commands;
using Halisaha.Application.Commands.Me;

namespace Halisaha.Api.Contracts.Auth;

/// <summary>Telefona dönen oturum: <see cref="AuthResponse"/>'un alanları ve <c>refreshToken</c>.</summary>
public sealed record MobileAuthResponse(Guid UserId, string AccessToken, int ExpiresIn, string RefreshToken)
{
    public static MobileAuthResponse From(AuthResult result) => new(
        result.UserId, result.AccessToken.Value, (int)result.AccessToken.ExpiresIn.TotalSeconds, result.RefreshToken.Value);

    // Cevap loglanırsa token'lar log'a düşmesin.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"UserId = {UserId}, AccessToken = ***, ExpiresIn = {ExpiresIn}, RefreshToken = ***");
        return true;
    }
}

public sealed record MobileSessionRequest(string? RefreshToken)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("RefreshToken = ***");
        return true;
    }
}

public sealed record MobileChangePasswordRequest(string? CurrentPassword, string? NewPassword, string? RefreshToken)
{
    public ChangePasswordCommand ToCommand(Guid actorId) => new(actorId, CurrentPassword ?? string.Empty, NewPassword ?? string.Empty, RefreshToken);

    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("CurrentPassword = ***, NewPassword = ***, RefreshToken = ***");
        return true;
    }
}
