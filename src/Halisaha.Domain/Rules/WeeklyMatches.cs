namespace Halisaha.Domain.Rules;

/// <summary>
/// "Her hafta" (Dilim 35): bir maç haftaya aynı gün ve saatte kendiliğinden yeniden açılır, eski kadroya "bu hafta var mısın?" sorulur.
/// Zamanlar ve kimin sorulacağı tek yerde; maçı <c>Match.OpenNextWeek</c>, soruları <see cref="RequestPolicy.CallRegulars"/> kurar.
/// </summary>
public static class WeeklyMatches
{
    /// <summary>Yeni hafta, maç başladıktan bu kadar sonra açılır: kadro artık değişmez ve oynayanlar maçı daha unutmamıştır.</summary>
    public static readonly TimeSpan OpensAfterStart = TimeSpan.FromHours(2);

    /// <summary>
    /// Cevap bekleyen kadronun yeri maça bu kadar kalana dek tutulur: Ara o yerleri boş saymaz. Sonra herkese açılır; cevap vermeyen
    /// yer kaldıysa yine "varım" diyebilir.
    /// </summary>
    public static readonly TimeSpan SpotsHeldUntil = TimeSpan.FromHours(48);

    /// <summary>
    /// Zincirin son kaç maçının kadrosuna sorulur. Bir olsaydı bir hafta gelemeyen kişiye bir daha hiç sorulmazdı; iki hafta üst üste
    /// kadroda olmayan düşer.
    /// </summary>
    public const int RosterWeeks = 2;

    /// <summary>Tekrar, maç başladıktan sonra en geç bu kadar içinde açılabilir ("haftaya da oynayalım").</summary>
    public static readonly TimeSpan CanStartRepeatingFor = TimeSpan.FromDays(7);

    /// <summary>Uygulama bir süre kapalı kaldıysa geçmişte ya da birkaç saat sonrasında maç açılmasın: en az bu kadar ileride.</summary>
    private static readonly TimeSpan MinNotice = TimeSpan.FromHours(24);

    public static DateTimeOffset NextStart(DateTimeOffset startsAt, DateTimeOffset now)
    {
        // Türkiye'de yaz saati yok: yedi gün sonrası aynı yerel saat.
        var next = startsAt.AddDays(7);
        while (next < now + MinNotice)
        {
            next = next.AddDays(7);
        }

        return next;
    }

    public static bool AreSpotsHeld(DateTimeOffset startsAt, DateTimeOffset now) => startsAt > now + SpotsHeldUntil;

    /// <summary>
    /// Kime sorulacak: önce son maçın kadrosu, sonra bir öncekinde olup sonuncuda olmayanlar; organizatör ve son maçta kadrodan
    /// çıkarılanlar hariç, herkes bir kez.
    /// </summary>
    public static IReadOnlyList<Guid> Regulars(
        Guid organizerId, IEnumerable<Guid> lastRoster, IEnumerable<Guid> rosterBefore, IReadOnlySet<Guid> removedFromLast) =>
        [.. lastRoster.Concat(rosterBefore).Where(id => id != organizerId && !removedFromLast.Contains(id)).Distinct()];
}
