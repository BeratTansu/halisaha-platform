using Halisaha.Api.Authentication;

namespace Halisaha.Api.Contracts.Auth;

/// <summary><c>GET /api/auth/options</c>: <c>{ google }</c>, Google düğmesi gösterilsin mi.</summary>
public sealed record SignInOptionsResponse(bool Google, bool PhoneAlerts);

/// <summary>Google'dan dönen kişi: <c>needsPassword</c> ise aynı e-postalı hesabın parolası sorulur, değilse kısa kayıt.</summary>
public sealed record GoogleTicketResponse(string Email, string? FirstName, string? LastName, bool NeedsPassword)
{
    public static GoogleTicketResponse From(GoogleTicket t) => new(t.Google.Email, t.Google.FirstName, t.Google.LastName, t.NeedsPassword);

    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"NeedsPassword = {NeedsPassword}");
        return true;
    }
}

public sealed record GoogleRegisterRequest(string? FirstName, string? LastName, int PreferredDistrictId, bool IsAdult = false)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"PreferredDistrictId = {PreferredDistrictId}, IsAdult = {IsAdult}");
        return true;
    }
}

public sealed record GoogleLinkRequest(string? Password)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Password = ***");
        return true;
    }
}
