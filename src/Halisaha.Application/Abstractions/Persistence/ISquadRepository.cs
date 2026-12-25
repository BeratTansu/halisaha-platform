using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Takımın yazma tarafı (Karar 42). Kilit sırası her yerde aynı: <b>profil → takım → maç</b>. Kilit izlenen varlık yokken alınır, veri
/// bütün kilitlerden SONRA yüklenir (maç kilidindeki kural).
/// </summary>
public interface ISquadRepository
{
    /// <summary>Takım satırlarını Id sırasıyla kilitler (FOR NO KEY UPDATE). Transaction içinde, hiçbir varlık izlenmeden çağrılır.</summary>
    Task LockAsync(IReadOnlyCollection<Guid> squadIds, CancellationToken cancellationToken);

    /// <summary>Üyeleri ve çıkarılanlarıyla, izlenen hâliyle; yoksa <c>null</c>. Kapanmış takım da döner.</summary>
    Task<Squad?> GetAsync(Guid squadId, CancellationToken cancellationToken);

    /// <summary>Kişinin üyesi olduğu açık takımlar.</summary>
    Task<IReadOnlyList<Guid>> ListIdsOfAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Kişinin açık takımlardaki üyelik ve kaptanlık sayısı.</summary>
    Task<(int Memberships, int Captaincies)> CountOfAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Takımın hesabı etkin üyeleri (silinmemiş, askıda değil).</summary>
    Task<IReadOnlySet<Guid>> ListActiveMembersAsync(Guid squadId, CancellationToken cancellationToken);

    /// <summary>Kişi ile <paramref name="others"/>'tan biri arasında, iki yönden birinde engel var mı.</summary>
    Task<bool> IsBlockedWithAnyAsync(Guid userId, IReadOnlyCollection<Guid> others, CancellationToken cancellationToken);

    /// <summary>Takımın başlamamış açık maçları; <paramref name="onRoster"/> verildiyse yalnızca onun kadrosunda olduğu.</summary>
    Task<IReadOnlyList<Guid>> ListUpcomingMatchIdsAsync(Guid squadId, Guid? onRoster, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Takımın iptal edilmemiş, bu ana <paramref name="gap"/>'ten yakın başka maçı var mı.</summary>
    Task<bool> HasMatchNearAsync(Guid squadId, DateTimeOffset startsAt, TimeSpan gap, Guid? exceptMatchId, CancellationToken cancellationToken);

    /// <summary>Maçın takımı; takım maçı değilse ya da maç yoksa <c>null</c>. Kilitten önce, takım satırını bilmek için.</summary>
    Task<Guid?> GetSquadIdOfMatchAsync(Guid matchId, CancellationToken cancellationToken);

    Task<SquadLink?> GetLinkAsync(Guid linkId, CancellationToken cancellationToken);

    /// <summary>İptal edilmemiş bağlantıyı iptal eder (tek UPDATE, hemen: yenisi eklenmeden önce index boşalsın).</summary>
    Task RevokeLinksAsync(Guid squadId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Bu takımdan bu oyuncuya bütün davet satırları, izlenen.</summary>
    Task<IReadOnlyList<SquadInvitation>> ListInvitationsAsync(Guid squadId, Guid playerId, CancellationToken cancellationToken);

    Task<SquadInvitation?> GetInvitationAsync(Guid invitationId, CancellationToken cancellationToken);

    /// <summary>Süresi dolmuş ya da beklemesi bitmiş davetleri hemen siler: yenisi unique index'e takılmasın.</summary>
    Task DeleteEndedInvitationsAsync(Guid squadId, Guid playerId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Kapanan takımın bekleyen davetleri ve bağlantısı.</summary>
    Task DeleteOffersAsync(Guid squadId, CancellationToken cancellationToken);

    Task<SquadAnswer?> GetAnswerAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken);

    /// <summary>"Varım" diyenler; hesabı etkin olanlar.</summary>
    Task<IReadOnlyList<Guid>> ListComingAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>Kişinin bu maçlardaki cevaplarını siler (takımdan çıktı ya da askıya alındı).</summary>
    Task DeleteAnswersAsync(Guid userId, IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken);

    /// <summary>
    /// Saklama (KVKK): <paramref name="answersBefore"/>'dan önce başlamış maçların cevapları, bitmiş davet ve bağlantılar, eski takım
    /// bildirimleri; silinen satır sayısı.
    /// </summary>
    Task<int> DeleteObsoleteAsync(
        DateTimeOffset answersBefore, DateTimeOffset offersEndedBefore, DateTimeOffset reportsBefore, CancellationToken cancellationToken);

    Task<bool> HasOpenReportAsync(Guid squadId, Guid reporterId, CancellationToken cancellationToken);
    Task<int> CountReportsSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Takımın incelenmemiş bildirimleri, izlenen.</summary>
    Task<IReadOnlyList<SquadReport>> ListOpenReportsAsync(Guid squadId, CancellationToken cancellationToken);

    void Add(Squad squad);
    void Add(SquadLink link);
    void Add(SquadInvitation invitation);
    void Add(SquadAnswer answer);
    void Add(SquadReport report);
    void Remove(SquadInvitation invitation);
}
