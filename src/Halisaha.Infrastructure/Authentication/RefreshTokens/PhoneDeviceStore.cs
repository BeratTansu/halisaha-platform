using Halisaha.Application.Abstractions.Phones;
using Halisaha.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Authentication.RefreshTokens;

/// <inheritdoc cref="IPhoneDevices"/>
internal sealed class PhoneDeviceStore(HalisahaDbContext context, TimeProvider timeProvider) : IPhoneDevices
{
    public async Task<bool> RegisterAsync(PhoneRegistration registration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(registration);
        var token = RefreshTokenSecret.Hash(registration.RefreshToken);
        var familyId = await (from family in Open()
                              join refresh in context.Set<RefreshToken>() on family.Id equals refresh.FamilyId
                              where refresh.TokenHash == token && refresh.ConsumedAt == null
                              select (Guid?)family.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (familyId is not { } id)
        {
            return false;
        }

        // Aynı telefonda başka biri giriş yaptıysa adres eski oturumdan bu oturuma geçer: önceki kişinin bildirimi burada çıkmaz.
        var key = RefreshTokenSecret.Hash(registration.Key);
        await context.PhoneDevices
            .Where(d => d.FamilyId == id || d.Address == registration.Address || d.KeyHash == key)
            .ExecuteDeleteAsync(cancellationToken);
        context.PhoneDevices.Add(new PhoneDevice(id, registration.Address, key, timeProvider.GetUtcNow()));
        return true;
    }

    public Task ForgetAsync(string key, CancellationToken cancellationToken)
    {
        var hash = RefreshTokenSecret.Hash(key);
        return context.PhoneDevices.Where(d => d.KeyHash == hash).ExecuteDeleteAsync(cancellationToken);
    }

    public Task<Guid?> FindOwnerAsync(string key, CancellationToken cancellationToken)
    {
        var hash = RefreshTokenSecret.Hash(key);
        return (from device in context.PhoneDevices
                join family in Open() on device.FamilyId equals family.Id
                where device.KeyHash == hash && context.ActivePlayerProfiles.Any(p => p.UserId == family.UserId)
                select (Guid?)family.UserId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListAddressesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        await (from device in context.PhoneDevices
               join family in Open() on device.FamilyId equals family.Id
               where userIds.Contains(family.UserId)
               select device.Address)
            .ToListAsync(cancellationToken);

    public Task RemoveAddressAsync(string address, CancellationToken cancellationToken) =>
        context.PhoneDevices.Where(d => d.Address == address).ExecuteDeleteAsync(cancellationToken);

    public Task<int> DeleteEndedAsync(CancellationToken cancellationToken) =>
        context.PhoneDevices.Where(d => !Open().Any(f => f.Id == d.FamilyId)).ExecuteDeleteAsync(cancellationToken);

    private IQueryable<RefreshTokenFamily> Open()
    {
        var now = timeProvider.GetUtcNow();
        return context.Set<RefreshTokenFamily>().Where(f => f.RevokedAt == null && f.ExpiresAt > now);
    }
}
