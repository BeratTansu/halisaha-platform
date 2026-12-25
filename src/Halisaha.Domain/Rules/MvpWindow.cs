namespace Halisaha.Domain.Rules;

/// <summary>
/// MVP oylaması ne zaman açık. Tek maçta tamamlanınca başlar; iki takımın bağlı maçında (Karar 42-7) ikisi de tamamlanınca, en geç ilk
/// tamamlanmadan 48 saat sonra. İkisinde de 48 saat sürer. Komut ve puan sayfası aynı yerden okur.
/// </summary>
public readonly record struct MvpWindow(DateTimeOffset OpensAt, DateTimeOffset ClosesAt)
{
    public bool IsOpenAt(DateTimeOffset now) => now >= OpensAt && now <= ClosesAt;

    public static MvpWindow? Of(DateTimeOffset? completedAt, bool isPaired, DateTimeOffset? opponentCompletedAt)
    {
        var opensAt = !isPaired ? completedAt : (completedAt, opponentCompletedAt) switch
        {
            ({ } mine, { } theirs) => Later(mine, theirs, Earlier(mine, theirs) + MatchRules.MvpVotingWindow),
            _ => (completedAt ?? opponentCompletedAt) + MatchRules.MvpVotingWindow,
        };
        return opensAt is { } at ? new MvpWindow(at, at + MatchRules.MvpVotingWindow) : null;
    }

    // İkincisi 48 saatten geç tamamlanırsa pencere çoktan açılmıştır, geriye alınmaz.
    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b, DateTimeOffset latest)
    {
        var later = a > b ? a : b;
        return later < latest ? later : latest;
    }

    private static DateTimeOffset Earlier(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
