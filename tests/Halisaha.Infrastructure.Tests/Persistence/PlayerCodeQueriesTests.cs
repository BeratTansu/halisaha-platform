using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Infrastructure.Identity;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>Kodla bulma gerçek PostgreSQL'de (Dilim 10): tam eşleşme, tek SQL, "Ad S."; aynı kod ikinci kez yazılamaz.</summary>
[Collection(PostgresCollection.Name)]
public sealed class PlayerCodeQueriesTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private readonly CommandLog _commands = new();
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddLogging(b => b.AddProvider(_commands)));
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task FindByCode_ReturnsOnlyThatPlayer_AsNameInitial_InOneCommand()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var mert = await CreatePlayerAsync("Mert", "Kaya", districtId, "MERT2345");
        await CreatePlayerAsync("Mert", "Koç", districtId, "MERT2346"); // komşu kod: önek araması olsaydı karışırdı
        _commands.Clear();

        using var scope = _services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserQueries>();
        var found = await users.FindPlayerByCodeAsync("MERT2345", CancellationToken.None);

        Assert.Single(_commands.Commands);
        Assert.Equal((mert, "Mert K.", Position.Forward), (found!.PlayerId, found.DisplayName, found.Position));
        Assert.Null(await users.FindPlayerByCodeAsync("MERT2347", CancellationToken.None));
        Assert.Null(await users.FindPlayerByCodeAsync("MERT234", CancellationToken.None)); // önek tek başına bulmaz
    }

    [Fact]
    public async Task TheSameCodeCannotBeGivenTwice()
    {
        var districtId = await _graph.CreateDistrictAsync();
        await CreatePlayerAsync("Ahmet", "Yılmaz", districtId, "SAME2345");

        await DbAssert.ThrowsUniqueViolationAsync(
            () => CreatePlayerAsync("Emre", "Koç", districtId, "SAME2345"), "IX_PlayerProfiles_Code");
    }

    private async Task<Guid> CreatePlayerAsync(string firstName, string lastName, int districtId, string code)
    {
        var userId = Guid.NewGuid();
        var email = $"{userId:N}@test.local";
        await using var context = fixture.CreateContext();
        context.Users.Add(new ApplicationUser
        {
            Id = userId,
            FirstName = firstName,
            LastName = lastName,
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            CreatedAt = TestClock.Now,
        });
        context.PlayerProfiles.Add(new PlayerProfile(userId, Position.Forward, skillLevel: 3, districtId, code));
        await context.SaveChangesAsync();
        return userId;
    }
}
