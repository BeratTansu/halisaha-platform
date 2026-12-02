using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Authorization;
using Halisaha.Infrastructure.Identity;
using Halisaha.Infrastructure.Tests.Fixtures;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Infrastructure.Tests.TestData;

/// <summary>Identity testlerinin ortak verisi ve "DB'de ne var" sorguları (her zaman ayrı bir context'ten).</summary>
public static class TestUsers
{
    /// <summary>C3 politikasını karşılayan parola (8+ karakter, rakam, küçük harf).</summary>
    public const string ValidPassword = "halisaha1";

    public static string UniqueEmail() => $"{Guid.NewGuid():N}@test.local";

    public static NewIdentityUser New(string? email = null, Guid? userId = null) => new(
        userId ?? Guid.NewGuid(),
        email ?? UniqueEmail(),
        "Ahmet",
        "Yılmaz",
        "+90 555 000 00 00",
        TestClock.Now);

    /// <summary>
    /// Kullanıcıyı Identity'nin kendi servisleriyle Admin yapar (rol yoksa önce rolü oluşturur). Testler aynı
    /// collection'da sırayla koştuğu için rol oluşturmada yarış yok.
    /// </summary>
    public static async Task MakeAdminAsync(this IServiceProvider services, Guid userId)
    {
        await using var scope = services.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(Roles.Admin))
        {
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(Roles.Admin))).Succeeded);
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new InvalidOperationException("User not found.");
        Assert.True((await users.AddToRoleAsync(user, Roles.Admin)).Succeeded);
    }

    public static async Task<bool> UserExistsAsync(this PostgresFixture fixture, Guid userId)
    {
        await using var context = fixture.CreateContext();
        return await context.Users.AnyAsync(u => u.Id == userId);
    }

    public static async Task<bool> ProfileExistsAsync(this PostgresFixture fixture, Guid userId)
    {
        await using var context = fixture.CreateContext();
        return await context.PlayerProfiles.AnyAsync(p => p.UserId == userId);
    }

    public static async Task<int> CountUsersWithNormalizedEmailAsync(this PostgresFixture fixture, string email)
    {
        await using var context = fixture.CreateContext();
        var normalized = email.ToUpperInvariant();
        return await context.Users.CountAsync(u => u.NormalizedEmail == normalized);
    }
}
