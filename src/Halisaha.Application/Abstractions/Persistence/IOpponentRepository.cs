using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Rakip ilanı, teklif ve bağlı maçın yazma tarafı (Karar 42, Paket 2). İlanı takımın, teklifi iki takımın satır kilidi korur; kendi
/// kilitleri yoktur. Kilitten önce okunan Id'ler (takımlar, maç) sonradan değişmez.
/// </summary>
public interface IOpponentRepository
{
    /// <summary>Takımın açık ilanları, izlenen hâliyle.</summary>
    Task<IReadOnlyList<SquadAd>> ListOpenAdsAsync(Guid squadId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<SquadAd?> GetAdAsync(Guid adId, CancellationToken cancellationToken);
    Task<SquadOffer?> GetOfferAsync(Guid offerId, CancellationToken cancellationToken);

    /// <summary>Teklifin değişmeyen uçları: takımlar, gönderen, bağlanacak maç. Kilitten önce okunur; yoksa <c>null</c>.</summary>
    Task<OfferEnds?> GetOfferEndsAsync(Guid offerId, CancellationToken cancellationToken);
    Task<Guid?> GetSquadIdOfAdAsync(Guid adId, CancellationToken cancellationToken);
    Task<Guid?> GetSquadIdByCodeAsync(Guid code, CancellationToken cancellationToken);

    /// <summary>İki takım daha önce karşılaştı mı (bağlı maçları başladı).</summary>
    Task<bool> HavePlayedAsync(Guid squadId, Guid otherSquadId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<OfferFacts> GetFactsAsync(Guid fromSquadId, Guid toSquadId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Kabul edilen teklifle birlikte yaşayamayacak bekleyen teklifler: iki takımdan birinin, aynı ilana, aynı maça ya da yakın saate.</summary>
    Task<IReadOnlyList<SquadOffer>> ListConflictingAsync(SquadOffer accepted, TimeSpan gap, CancellationToken cancellationToken);

    /// <summary>Maçın ve (varsa) bağlı olduğu maçın takımları.</summary>
    Task<IReadOnlyList<Guid>> ListSquadIdsOfGameAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>Bağı olan, saha hatırlatması zamanı gelmiş maçlar (sahayı tutacak tarafınki).</summary>
    Task<IReadOnlyList<Guid>> ListBookingReminderDueAsync(DateTimeOffset now, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>Skoru bu andan önce yazılmış, hâlâ cevapsız bağların birer maçı.</summary>
    Task<IReadOnlyList<Guid>> ListSilentScoresAsync(DateTimeOffset proposedBefore, CancellationToken cancellationToken);

    Task<int> DeleteObsoleteAsync(DateTimeOffset adsEndedBefore, DateTimeOffset offersSentBefore, CancellationToken cancellationToken);
    void Add(SquadAd ad);
    void Add(SquadOffer offer);
    void Add(MatchPairing pairing);
}

public sealed record OfferEnds(Guid FromSquadId, Guid ToSquadId, Guid SentById, Guid? MatchId);
