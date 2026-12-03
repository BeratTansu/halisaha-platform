using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Authorization;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Infrastructure.Tests.Identity;

/// <summary>
/// Yenilemenin okuduğu roller gerçek Identity'de (Dilim 11): token'dan değil veritabanından, her seferinde güncel.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class IdentityRolesTests(PostgresFixture fixture) : IAsyncLifetime
{
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture);
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task Player_HasNoRoles_AndAfterBecomingAdmin_TheNextReadSaysAdmin()
    {
        var ahmet = await CreateUserAsync();

        Assert.Empty((await GetRolesAsync(ahmet))!);
        await _services.MakeAdminAsync(ahmet);

        Assert.Equal([Roles.Admin], await GetRolesAsync(ahmet));
    }

    [Fact]
    public async Task UnknownUser_IsNull()
    {
        Assert.Null(await GetRolesAsync(Guid.NewGuid()));
    }

    // Identity'nin kendi yoluyla (güvenlik damgası dahil): rol vermek onu ister.
    private async Task<Guid> CreateUserAsync()
    {
        var user = TestUsers.New();
        await using var scope = _services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
            async _ => Assert.Equal(IdentityCreationStatus.Succeeded, (await identity.CreateUserAsync(user, TestUsers.ValidPassword)).Status),
            CancellationToken.None);
        return user.UserId;
    }

    private async Task<IReadOnlyList<string>?> GetRolesAsync(Guid userId)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IIdentityService>().GetRolesAsync(userId);
    }
}
