using FluentValidation;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Authorization;
using Halisaha.Application.Commands.Google;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;

namespace Halisaha.Application.Tests.Commands.Google;

/// <summary>
/// Google'la giriş (Dilim 37). Asıl kural: aynı e-posta tek başına hesabı açmaz; kendiliğinden bağlanma yalnızca iki taraf da kesinse.
/// </summary>
public sealed class GoogleSignInHandlerTests
{
    private static readonly Guid Ayse = Guid.Parse("8d2f4a6c-1e3b-4c5d-9a7f-0b2c4d6e8f10");
    private static readonly GoogleIdentity Gmail = new("google-1", "ayse@gmail.com", EmailVerified: true, IsAuthoritative: true, "Ayşe", "Kaya");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeIdentityService _identity;
    private readonly FakeUserQueries _users = new();
    private readonly FakeRefreshTokenStore _sessions;

    public GoogleSignInHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _identity = new FakeIdentityService(_log, _unitOfWork);
        _sessions = new FakeRefreshTokenStore(_log, _unitOfWork);
    }

    private Task<GoogleSignInResult> SignInAsync(GoogleIdentity google) =>
        new GoogleSignInHandler(_identity, _users, _unitOfWork, _sessions, new FakeTokenService(_log)).HandleAsync(google, CancellationToken.None);

    private LinkGoogleHandler Link => new(_identity, _users, _unitOfWork, _sessions, new FakeTokenService(_log));

    [Fact]
    public async Task ALinkedAccount_SignsIn_ByTheGoogleId_EvenIfTheEmailIsNoLongerVerified()
    {
        _identity.GoogleMatch = new GoogleAccountMatch(Ayse, null, EmailOwnerConfirmed: false);

        var result = await SignInAsync(Gmail with { EmailVerified = false, IsAuthoritative = false });

        Assert.Equal((GoogleSignInOutcome.SignedIn, Ayse), (result.Outcome, result.Session!.UserId));
        Assert.Equal(Ayse, _sessions.StartedFor);
        Assert.Empty(_identity.GoogleLogins);
    }

    [Theory]
    [InlineData(false, true)] // GÜVENLİK: hesabın e-postası doğrulanmamış (başkası açmış olabilir)
    [InlineData(true, false)] // Google adresin bugünkü sahibinden emin değil
    [InlineData(false, false)]
    public async Task SameEmailAlone_NeverOpensTheAccount(bool confirmedHere, bool authoritative)
    {
        _identity.GoogleMatch = new GoogleAccountMatch(null, Ayse, confirmedHere);

        var result = await SignInAsync(Gmail with { IsAuthoritative = authoritative });

        Assert.Equal((GoogleSignInOutcome.NeedsPassword, (object?)null), (result.Outcome, result.Session));
        Assert.Empty(_identity.GoogleLogins);
        Assert.Null(_sessions.StartedFor);
    }

    [Fact]
    public async Task WhenBothSidesAreCertain_ItLinksAndSignsIn_InOneTransaction()
    {
        _identity.GoogleMatch = new GoogleAccountMatch(null, Ayse, EmailOwnerConfirmed: true);

        var result = await SignInAsync(Gmail);

        Assert.Equal(GoogleSignInOutcome.SignedIn, result.Outcome);
        Assert.Equal([(Ayse, "google-1")], _identity.GoogleLogins);
        Assert.Contains("identity.add_google (in transaction)", _log.Calls);
        Assert.Contains("sessions.start (in transaction)", _log.Calls);
    }

    [Fact]
    public async Task AnUnverifiedGoogleEmail_GoesNowhere_EvenWithoutAnAccountHere()
    {
        Assert.Equal(GoogleSignInOutcome.EmailNotVerified, (await SignInAsync(Gmail with { EmailVerified = false, IsAuthoritative = false })).Outcome);

        _identity.GoogleMatch = new GoogleAccountMatch(null, Ayse, EmailOwnerConfirmed: true);
        Assert.Equal(GoogleSignInOutcome.EmailNotVerified, (await SignInAsync(Gmail with { EmailVerified = false })).Outcome);
        Assert.Null(_sessions.StartedFor);
    }

    [Fact]
    public async Task NobodyHere_AsksForTheShortForm() =>
        Assert.Equal(GoogleSignInOutcome.NeedsRegistration, (await SignInAsync(Gmail)).Outcome);

    [Fact]
    public async Task AdminsAndSuspendedPlayers_DoNotGetASession_NorALink()
    {
        _identity.GoogleMatch = new GoogleAccountMatch(null, Ayse, EmailOwnerConfirmed: true);
        _identity.CurrentRoles = [Roles.Admin];
        Assert.Equal(GoogleSignInOutcome.NotForAdmins, (await SignInAsync(Gmail)).Outcome);

        _identity.CurrentRoles = [];
        _users.Suspended.Add(Ayse);
        Assert.Equal(GoogleSignInOutcome.Suspended, (await SignInAsync(Gmail)).Outcome);

        Assert.Empty(_identity.GoogleLogins);
        Assert.Null(_sessions.StartedFor);
    }

    [Fact]
    public async Task LinkingNeedsThePassword_CheckedOutsideTheTransaction()
    {
        var result = await Link.HandleAsync(new LinkGoogleCommand(Gmail, "halisaha1"), CancellationToken.None);

        Assert.Equal(Ayse, result.UserId);
        Assert.Equal([(Ayse, "google-1")], _identity.GoogleLogins);
        Assert.Equal("identity.verify (outside transaction)", _log.Calls[0]);
    }

    [Fact]
    public async Task AWrongPassword_ALockedAccount_AnAdmin_ASuspendedPlayer_LinkNothing()
    {
        async Task RefusedAsync(string code) =>
            Assert.Equal(code, (await Assert.ThrowsAsync<DomainException>(() => Link.HandleAsync(new LinkGoogleCommand(Gmail, "x"), CancellationToken.None))).Code);

        _identity.VerificationResult = CredentialVerificationResult.InvalidCredentials;
        await RefusedAsync("auth.invalid_credentials");
        _identity.VerificationResult = CredentialVerificationResult.LockedOut;
        await RefusedAsync("auth.locked_out");
        _identity.VerificationResult = CredentialVerificationResult.Succeeded(Ayse, [Roles.Admin]);
        await RefusedAsync("auth.google_admin");
        _identity.VerificationResult = CredentialVerificationResult.Succeeded(Ayse, []);
        _users.Suspended.Add(Ayse);
        await RefusedAsync("account.suspended");
        await Assert.ThrowsAsync<ValidationException>(() => Link.HandleAsync(new LinkGoogleCommand(Gmail, null), CancellationToken.None));

        Assert.Empty(_identity.GoogleLogins);
        Assert.Null(_sessions.StartedFor);
    }

    [Fact]
    public void PersonalData_IsNotInToString()
    {
        var text = $"{Gmail} {new LinkGoogleCommand(Gmail, "halisaha1")} {new RegisterWithGoogleCommand(Gmail, "Ayşe", "Kaya", 34, true)}";

        foreach (var secret in new[] { "ayse", "google-1", "Ayşe", "Kaya", "halisaha1" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }
    }
}
