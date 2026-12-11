using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.GetMe;

/// <summary>
/// Giriş yapmış kullanıcının kendi bilgileri. Sorgu: transaction yok, entity yüklenmez. İki SQL komutu: kullanıcı ve profili, sonra (profil varsa) özet.
/// </summary>
public sealed class GetMeHandler(IUserQueries users, IPlayerStatsQueries stats)
{
    public async Task<MeResult> HandleAsync(GetMeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ActorId == Guid.Empty)
        {
            // API sub'ı kimlik doğrulamada kontrol eder; buraya boş Id gelmesi bizim hatamızdır (500).
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        // Auth sözleşmesi (Karar 11): token geçerli ama sahibi sistemde yoksa cevap 401'dir, 404 değil.
        // /me adresi her zaman var; eksik olan kimlik. İstemci oturumu kapatır.
        var me = await users.GetMeAsync(query.ActorId, cancellationToken)
            ?? throw AuthErrors.Unauthenticated();

        if (me.Profile is null)
        {
            return me; // admin: oyuncu değil, özeti de yok
        }

        // İkinci komut: kendi özetin, başvuru listesindekiyle aynı fonksiyondan ve aynı eşiklerle (G4: kendin için de).
        var counts = await stats.GetAsync([query.ActorId], cancellationToken);
        var summary = counts.TryGetValue(query.ActorId, out var c) ? PlayerStats.Summarize(c.RatingCount, c.RatingAverage, c.RecentAttendance) : null;

        // Dilim 22: özellikler ham cevaplardan, sonuç ekranıyla aynı fonksiyonla (komut yok, bellekte).
        var profile = me.Profile;
        var (isPending, attributes, _) = AssessmentResult.Evaluate(
            profile.Answers.ToDictionary(a => a.Question, a => a.Answer), profile.PreferredPosition, profile.SecondaryPosition, profile.SkillLevel);
        return me with { Profile = profile with { Stats = summary, Assessment = new ProfileAssessment(isPending, attributes) } };
    }
}
