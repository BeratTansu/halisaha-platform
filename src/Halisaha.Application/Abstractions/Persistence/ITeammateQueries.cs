using Halisaha.Application.Queries.Players;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// "Birlikte oynadıklarım" (Dilim 10, karar 1A): tamamlanmış bir maçta ikisi de ŞU AN "geldi" olan oyuncular.
/// Yoklama düzeltilirse liste kendiliğinden düzelir (hesaplanır, saklanmaz). Organizatörün tamamlayınca kendiliğinden
/// "geldi" olması burada sayılır: sahada karşılaşmışlardır (E kuralı yalnızca güvenilirlik içindir).
/// </summary>
public interface ITeammateQueries
{
    /// <summary>
    /// Oyuncunun birlikte oynadıkları, en son oynanandan eskiye; en fazla <paramref name="take"/>. Tek SQL komutu.
    /// Kendisi listede yoktur; profili olmayan (admin) için boş liste.
    /// </summary>
    Task<IReadOnlyList<TeammateResult>> ListAsync(Guid playerId, int take, CancellationToken cancellationToken);

    /// <summary>İki oyuncu birlikte oynamış mı (listeyle aynı tanım). Davetin "birlikte oynadıklarım" yolu bunu sorar.</summary>
    Task<bool> PlayedTogetherAsync(Guid playerId, Guid otherId, CancellationToken cancellationToken);
}
