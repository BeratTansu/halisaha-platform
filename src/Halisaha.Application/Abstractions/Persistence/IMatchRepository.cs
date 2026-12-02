using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Match aggregate'ini yazmak için (Karar 10). Bugün yalnızca <see cref="Add"/>: yeni maç kilit gerektirmez, çünkü
/// henüz kimse onu göremez. Maçı değiştiren komutlar için <c>GetForUpdateAsync</c> (satır kilidi) Dilim 8'de, ilk
/// kullanıcısıyla (iptal) birlikte gelir. Kaydetmez: SaveChanges ve commit <see cref="IUnitOfWork"/>'ün işidir.
/// </summary>
public interface IMatchRepository
{
    /// <summary>Maçı organizatörün katılım kaydıyla birlikte ekler (aggregate tek parça kaydedilir).</summary>
    void Add(Match match);
}
