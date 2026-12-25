using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Matches;

/// <summary>
/// Bir kullanıcının bir maçla ilgili saklanan gerçekleri, SQL'den geldiği hâliyle (Dilim 13). Düğmeler ve rozet bundan
/// domain kuralıyla (<see cref="ViewerActions"/>) hesaplanır; sıralama kuralının SQL'de ikinci bir kopyası yazılmaz.
/// </summary>
/// <param name="PendingRequestId">Bu çiftin bekleyen isteği (en fazla bir tane, iş kuralı 9); yoksa <c>null</c>.</param>
/// <param name="ApplicationRejected">Organizatör bu kişinin bir başvurusunu reddetmiş mi (yalnızca o yön bağlar).</param>
/// <param name="IsPresent">Kadroda ve "geldi" işaretli mi (Dilim 14, Puan ver düğmesi). Yalnızca detay doldurur; arama ilişkiye bakar.</param>
/// <param name="RemovedFromRoster">Organizatör bu kişiyi kadrodan çıkarmış mı (Dilim 16).</param>
public sealed record MatchViewerRow(
    bool IsOrganizer,
    bool IsParticipant,
    Guid? PendingRequestId,
    RequestType? PendingRequestType,
    bool ApplicationRejected,
    bool IsPresent = false,
    bool RemovedFromRoster = false,
    bool IsListed = true)
{
    public ViewerFacts ToFacts() => new(
        IsOrganizer,
        IsParticipant,
        PendingRequestId is { } id && PendingRequestType is { } type ? new PendingRequestFact(id, type) : null,
        ApplicationRejected,
        IsPresent,
        RemovedFromRoster,
        IsListed);
}
