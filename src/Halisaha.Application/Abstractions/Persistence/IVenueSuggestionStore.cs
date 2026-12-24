using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Saha önerileri (Dilim 36c).</summary>
public interface IVenueSuggestionStore
{
    void Add(VenueSuggestion suggestion);

    /// <summary>Karar için: satır kilitlenir ve takip edilir. İki yöneticinin aynı öneriye kararından ikincisi 409 görür.</summary>
    Task<VenueSuggestion?> GetForUpdateAsync(Guid suggestionId, CancellationToken cancellationToken);

    Task<int> CountPendingOfAsync(Guid playerId, CancellationToken cancellationToken);

    /// <summary>İlçede bu adda açık saha var mı. Harf büyüklüğüne ve Türkçe işaretlere bakmaz.</summary>
    Task<bool> IsListedAsync(int districtId, string name, CancellationToken cancellationToken);

    /// <summary>Bu oyuncunun aynı ad ve ilçeyle bekleyen önerisi var mı.</summary>
    Task<bool> HasPendingAsync(Guid playerId, int districtId, string name, CancellationToken cancellationToken);

    /// <summary>Oyuncunun kendi önerileri, en yeni üstte.</summary>
    Task<IReadOnlyList<VenueSuggestionResult>> ListOfAsync(Guid playerId, int take, CancellationToken cancellationToken);

    /// <summary>Yönetici listesi: bekleyenler en eski üstte, hepsi istenirse en yeni üstte.</summary>
    Task<IReadOnlyList<VenueSuggestionResult>> ListAsync(bool pendingOnly, int take, CancellationToken cancellationToken);

    Task<VenueSuggestionResult?> GetAsync(Guid suggestionId, CancellationToken cancellationToken);

    /// <summary>Karar verilmiş ve <paramref name="cutoff"/>'tan eski öneriler; bekleyen silinmez.</summary>
    Task<int> DeleteDecidedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
