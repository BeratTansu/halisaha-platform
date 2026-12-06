using Halisaha.Application.Queries.Me;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Hesap silmenin önizlemesi (Dilim 17, 17-2 B): silinirse hemen ne olur, ne kalır.</summary>
public interface IAccountDeletionQueries
{
    /// <summary>
    /// Oyuncunun başlamamış açık maçları (organizatörü olduğu ve kadrosunda olduğu), bu maçlardaki bekleyen istekleri ve
    /// oynadığı (tamamlanmış) maç sayısı. Kilitsiz okuma: silme komutu aynı maçları kilitledikten sonra kararı yeniden,
    /// güncel hâlden verir.
    /// </summary>
    Task<DeletionPreview> GetPreviewAsync(Guid playerId, DateTimeOffset now, CancellationToken cancellationToken);
}
