using Halisaha.Application.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <summary>
/// Telefon ve "kadroma göster" (Dilim 14, G2) tek UPDATE komutuyla: kullanıcı yüklenmez, change tracker'a girmez. İkisi aynı
/// satırda ve aynı komutta yazıldığı için yarım kalmış bir hâl (numara silinmiş ama anahtar açık) oluşamaz. Identity'nin
/// ConcurrencyStamp'ı değişmez: bu iki alan Identity'nin kendi akışlarına (parola, e-posta) dokunmaz.
/// </summary>
internal sealed class ContactSettingsStore(HalisahaDbContext context) : IContactSettingsStore
{
    public async Task<bool> UpdatePhoneAsync(Guid userId, string? phoneNumber, bool showOnRoster, CancellationToken cancellationToken)
    {
        var rows = await context.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(u => u.PhoneNumber, phoneNumber)
                    .SetProperty(u => u.ShowPhoneOnRoster, showOnRoster),
                cancellationToken);

        return rows == 1;
    }
}
