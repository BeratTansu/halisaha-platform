using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Infrastructure.Identity;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Infrastructure.Tests.Identity;

/// <summary>Dilim 23a: IdentityService.ResetPasswordAsync gerçek UserManager ve PostgreSQL ile, üretimdeki gibi transaction içinde.</summary>
[Collection(PostgresCollection.Name)]
public sealed class PasswordResetTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string NewPassword = "yeniparola2";

    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture);
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    private async Task<T> InTransactionAsync<T>(Func<IIdentityService, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        T result = default!;
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ => result = await work(identity), CancellationToken.None);
        return result;
    }

    private async Task<(NewIdentityUser User, string Token)> MertWithALinkAsync()
    {
        var mert = TestUsers.New();
        await InTransactionAsync(identity => identity.CreateUserAsync(mert, TestUsers.ValidPassword));
        var ticket = await InTransactionAsync(identity => identity.CreatePasswordResetAsync(mert.Email));
        return (mert, ticket!.Token);
    }

    private async Task<CredentialVerificationResult> SignInAsync(string email, string password)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IIdentityService>().VerifyCredentialsAsync(email, password);
    }

    [Fact]
    public async Task TheNewPasswordSignsIn_TheOldOneDoesNot()
    {
        var (mert, token) = await MertWithALinkAsync();

        var result = await InTransactionAsync(identity => identity.ResetPasswordAsync(mert.UserId, token, NewPassword));

        Assert.Equal(PasswordResetStatus.Succeeded, result.Status);
        Assert.Equal(CredentialVerificationStatus.Succeeded, (await SignInAsync(mert.Email, NewPassword)).Status);
        Assert.Equal(CredentialVerificationStatus.InvalidCredentials, (await SignInAsync(mert.Email, TestUsers.ValidPassword)).Status);
    }

    [Fact]
    public async Task TheLinkWorksOnce()
    {
        var (mert, token) = await MertWithALinkAsync();
        await InTransactionAsync(identity => identity.ResetPasswordAsync(mert.UserId, token, NewPassword));

        var again = await InTransactionAsync(identity => identity.ResetPasswordAsync(mert.UserId, token, "baskaparola3"));

        Assert.Equal(PasswordResetStatus.InvalidToken, again.Status);
        Assert.Equal(CredentialVerificationStatus.Succeeded, (await SignInAsync(mert.Email, NewPassword)).Status);
    }

    [Fact]
    public async Task AWeakPassword_IsRejected_AndTheLinkStillWorks() // kişi daha güçlü bir parolayla yeniden dener
    {
        var (mert, token) = await MertWithALinkAsync();

        var weak = await InTransactionAsync(identity => identity.ResetPasswordAsync(mert.UserId, token, "kisa1"));
        var strong = await InTransactionAsync(identity => identity.ResetPasswordAsync(mert.UserId, token, NewPassword));

        Assert.Equal(PasswordResetStatus.Rejected, weak.Status);
        Assert.NotEmpty(weak.Errors);
        Assert.Equal(PasswordResetStatus.Succeeded, strong.Status);
    }

    [Fact]
    public async Task ALockedAccount_IsUnlocked_ByTheReset()
    {
        var (mert, token) = await MertWithALinkAsync();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await SignInAsync(mert.Email, "yanlisparola9");
        }

        Assert.Equal(CredentialVerificationStatus.LockedOut, (await SignInAsync(mert.Email, TestUsers.ValidPassword)).Status);

        await InTransactionAsync(identity => identity.ResetPasswordAsync(mert.UserId, token, NewPassword));

        Assert.Equal(CredentialVerificationStatus.Succeeded, (await SignInAsync(mert.Email, NewPassword)).Status);
    }

    [Fact]
    public async Task TheFailedAttemptCounter_StartsAgain() // dört yanlış denemeden sonra sıfırlayan, bir yanlışta kilitlenmesin
    {
        var (mert, token) = await MertWithALinkAsync();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            await SignInAsync(mert.Email, "yanlisparola9");
        }

        await InTransactionAsync(identity => identity.ResetPasswordAsync(mert.UserId, token, NewPassword));
        await SignInAsync(mert.Email, "yanlisparola9");

        Assert.Equal(CredentialVerificationStatus.Succeeded, (await SignInAsync(mert.Email, NewPassword)).Status);
    }

    [Fact]
    public async Task ADeletedAccount_CannotBeRevived_WithAnOldLink() // silme damgayı da yeniler; bu kontrol ondan bağımsız
    {
        var (mert, token) = await MertWithALinkAsync();
        await using (var context = fixture.CreateContext())
        {
            await context.Users.Where(u => u.Id == mert.UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, (string?)null));
        }

        var result = await InTransactionAsync(identity => identity.ResetPasswordAsync(mert.UserId, token, NewPassword));

        Assert.Equal(PasswordResetStatus.InvalidToken, result.Status);
    }

    [Fact]
    public async Task UnknownUser_IsAnInvalidLink() =>
        Assert.Equal(PasswordResetStatus.InvalidToken,
            (await InTransactionAsync(identity => identity.ResetPasswordAsync(Guid.NewGuid(), "token", NewPassword))).Status);

    [Fact]
    public async Task ARolledBackReset_ChangesNothing() // oturumları kapatma başarısız olursa parola da eski kalır
    {
        var (mert, token) = await MertWithALinkAsync();

        await using (var scope = _services.CreateAsyncScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
            {
                await identity.ResetPasswordAsync(mert.UserId, token, NewPassword);
                throw new InvalidOperationException("sessions failed");
            }, CancellationToken.None));
        }

        Assert.Equal(CredentialVerificationStatus.Succeeded, (await SignInAsync(mert.Email, TestUsers.ValidPassword)).Status);
    }
}
