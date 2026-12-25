using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Hesap silinirken oyuncunun başlamamış açık maçlardaki izleri (Dilim 17, K7 ve K8). Kararı maçların ve isteklerin
/// ŞU ANKİ hâlinden verir (kilitten sonra yüklenmiş hâlleri): önizlemeden bu yana bir şey değiştiyse doğru olan yine
/// yapılır. Her adım mevcut kuralların kendisi (iptal, ayrılma, geri çekme, reddetme); yeni bir kural yok.
/// <list type="bullet">
/// <item>Bekleyen başvurusu: geri çekilir. Bekleyen daveti: reddedilir.</item>
/// <item>Organizatörü olduğu maç: iptal edilir. Kadrosunda olduğu maç: ayrılır, yeri boşalır.</item>
/// <item>Karar 42: organizatörü olduğu takım maçı iptal edilmez, takımın başka bir yöneticisine geçer (takımdan önce çıkmış olmalı).</item>
/// </list>
/// Başlamış, tamamlanmış ya da iptal edilmiş maçlara dokunulmaz: kadro, yoklama ve puanlar geçmiş olarak kalır (K9).
/// Dilim 26 Parti 2: askıya alma da aynı kuralı uygular (D2); dönen sayılar admin'e "N maç iptal, M maçtan çıktı" der.
/// </summary>
public static class AccountDeletion
{
    public static AccountDeletionOutcome Apply(
        Guid playerId, IReadOnlyCollection<Match> matches, IReadOnlyCollection<MatchRequest> pendingRequests, DateTimeOffset now,
        IReadOnlyCollection<Squad>? squads = null)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(pendingRequests);
        var byId = matches.ToDictionary(m => m.Id);

        // Önce istekler: iptal edilen bir maçta istek kuralı (maç açık olmalı) çalışmaz. Oyuncunun kendi maçında
        // bekleyen isteği olmaz (organizatör kadrodadır), yani sıra bir sonucu değiştirmez; yalnızca güvenli olanı.
        foreach (var request in pendingRequests)
        {
            if (request.PlayerId != playerId)
            {
                throw new ArgumentException($"Request {request.Id} belongs to another player.", nameof(pendingRequests));
            }

            if (request.Status != RequestStatus.Pending
                || !byId.TryGetValue(request.MatchId, out var match)
                || !IsUpcoming(match, now))
            {
                continue;
            }

            if (request.Type == RequestType.Application)
            {
                RequestPolicy.Withdraw(match, request, playerId, now);
            }
            else
            {
                RequestPolicy.Reject(match, request, playerId, now);
            }
        }

        var (cancelled, left) = (0, 0);
        foreach (var match in matches.Where(m => IsUpcoming(m, now)))
        {
            // Karar 42-8: takım kişiden uzun yaşar. Maçı takımın başka bir yöneticisine geçer, iptal olmaz.
            if (match.SquadId is { } squadId && match.IsOrganizer(playerId)
                && squads?.FirstOrDefault(s => s.Id == squadId) is { IsClosed: false } squad)
            {
                SquadRosters.LeaveWithSquad(match, squad, playerId, now);
                left++;
            }
            else if (match.IsOrganizer(playerId))
            {
                match.Cancel(playerId, now);
                cancelled++;
            }
            else if (match.IsParticipant(playerId))
            {
                match.Withdraw(playerId, now);
                left++;
            }
        }

        return new AccountDeletionOutcome(cancelled, left);
    }

    private static bool IsUpcoming(Match match, DateTimeOffset now) => match.Status == MatchStatus.Open && !match.HasStarted(now);
}

/// <summary>Kuralın sonucu: iptal edilen maç (organizatörüydü) ve ayrıldığı maç (kadrodaydı) sayısı.</summary>
public sealed record AccountDeletionOutcome(int CancelledMatches, int LeftMatches);
