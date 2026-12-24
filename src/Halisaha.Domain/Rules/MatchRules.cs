namespace Halisaha.Domain.Rules;

/// <summary>Business rule limits in one place. Change a rule here, not in the code that uses it.</summary>
public static class MatchRules
{
    /// <summary>After the start time, the organizer has this long to mark the match as completed.</summary>
    public static readonly TimeSpan CompletionWindow = TimeSpan.FromDays(7);

    /// <summary>After completion, attendance can be recorded for this long.</summary>
    public static readonly TimeSpan AttendanceWindow = TimeSpan.FromHours(48);

    /// <summary>After completion, players can rate each other for this long.</summary>
    public static readonly TimeSpan RatingWindow = TimeSpan.FromDays(7);

    /// <summary>After completion, the player of the match can be voted for this long (Dilim 22, N22-8); then it is announced.</summary>
    public static readonly TimeSpan MvpVotingWindow = TimeSpan.FromHours(48);

    /// <summary>After completion, a present player can write his own goals and assists for this long (Dilim 30); same as rating.</summary>
    public static readonly TimeSpan StatsDeclarationWindow = RatingWindow;

    /// <summary>
    /// The organizer enters the score and approves the declarations for this long (Dilim 30): a week more than the players have, so a
    /// declaration written in the last minute can still be approved.
    /// </summary>
    public static readonly TimeSpan StatsApprovalWindow = TimeSpan.FromDays(14);

    /// <summary>Highest goals, assists or team score that can be written: a typing limit, not a football rule.</summary>
    public const int MaxStat = 99;

    /// <summary>Fewer counted votes than this: no player of the match (N22-8). Two votes would tell who voted for whom.</summary>
    public const int MinMvpVotes = 3;

    /// <summary>
    /// How far ahead a match can be scheduled. Pitch games are planned days or a few weeks ahead; without a limit a
    /// match dated years ahead would sit in search results (Dilim 7).
    /// </summary>
    public static readonly TimeSpan MaxScheduleAhead = TimeSpan.FromDays(30);

    /// <summary>The roster is reminded of its match this long before the start (Dilim 35), once.</summary>
    public static readonly TimeSpan ReminderBefore = TimeSpan.FromHours(24);

    /// <summary>The organizer's free text (Karar 10). The API validator uses the same constant for an early error.</summary>
    public const int MaxDescriptionLength = 500;

    /// <summary>
    /// Price per player in whole lira (Dilim 34), optional and only informative: the app takes no money. The upper limit catches a typing
    /// mistake (the price of the whole pitch, one zero too many), it is not a market rule.
    /// </summary>
    public const int MinPricePerPlayer = 1;
    public const int MaxPricePerPlayer = 5000;

    public const int MinCapacity = 2;
    public const int MaxCapacity = 30;

    /// <summary>"Kaça kaç?" sınırları (Dilim 16): 2'ye 2'den 11'e 11'e. Kapasite bundan hesaplanır (<c>MatchSizes</c>).</summary>
    public const int MinTeamSize = 2;
    public const int MaxTeamSize = 11;

    /// <summary>G4: bu kadar puan birikmeden ortalama gösterilmez; tek puanlı ortalama puanı kimin verdiğini ele verir.</summary>
    public const int MinRatingsForAverage = 3;

    /// <summary>Güvenilirlik özeti son bu kadar uygun maça bakar (Dilim 9, Karar 3A): eski bir "gelmedi" zamanla özetten düşer.</summary>
    public const int ReliabilityWindow = 10;

    /// <summary>Bu kadar uygun maç olmadan güvenilirlik gösterilmez (G4'teki eşikle aynı): tek kötü gün etiket olmasın.</summary>
    public const int MinMatchesForReliability = 3;

    public const int MinScore = 1;
    public const int MaxScore = 5;
    public const int MinSkillLevel = 1;
    public const int MaxSkillLevel = 5;

    /// <summary>
    /// Profil soruları cevaplanana kadar yeni bir profilin seviyesi (Dilim 22): ölçeğin ortası. Kayıt artık seviye sormaz.
    /// </summary>
    public const int ProvisionalSkillLevel = 3;
}