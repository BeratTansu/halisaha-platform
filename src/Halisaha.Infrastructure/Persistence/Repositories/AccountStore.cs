using Halisaha.Application.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <summary>
/// Kullanıcı satırına tek UPDATE komutuyla yazar (Dilim 17): kullanıcı yüklenmez, change tracker'a girmez. Açık bir
/// transaction varsa onun içinde çalışır (EF komutu context'in transaction'ına bağlar).
/// </summary>
internal sealed class AccountStore(HalisahaDbContext context) : IAccountStore
{
    public async Task<bool> UpdateNameAsync(Guid userId, string firstName, string lastName, CancellationToken cancellationToken)
    {
        var rows = await context.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(u => u.FirstName, firstName)
                    .SetProperty(u => u.LastName, lastName),
                cancellationToken);

        return rows == 1;
    }
}
