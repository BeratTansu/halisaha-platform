using Halisaha.Web.Api;

namespace Halisaha.Web.Matches;

/// <summary>Skor, gol ve asistin Türkçesi (Dilim 30).</summary>
public static class StatsText
{
    /// <summary>"2 gol · 1 asist"; sıfır olan yazılmaz, ikisi de sıfırsa "Gol ve asist yok".</summary>
    public static string Line(int goals, int assists) => (goals, assists) switch
    {
        (0, 0) => "Gol ve asist yok",
        (_, 0) => $"{goals} gol",
        (0, _) => $"{assists} asist",
        _ => $"{goals} gol · {assists} asist",
    };

    public static string Line(StatLine line) => Line(line.Goals, line.Assists);

    /// <summary>Karma maçta "Takım 1" / "Takım 2" (sahadaki adlar); rakipli maçta "Takımımız" / "Rakip".</summary>
    public static string Team(MatchType type, Team team) => (type, team) switch
    {
        (MatchType.WithOpponent, Api.Team.A) => "Takımımız",
        (MatchType.WithOpponent, _) => "Rakip",
        (_, Api.Team.A) => "Takım 1",
        _ => "Takım 2",
    };

    public static string Outcome(MatchOutcome outcome) => outcome switch
    {
        MatchOutcome.Won => "Galibiyet",
        MatchOutcome.Drawn => "Beraberlik",
        _ => "Mağlubiyet",
    };

    /// <summary>"Takım 1: goller skordan 2 fazla. Takım 2: asistler skordan 1 fazla."</summary>
    public static string Overflow(MatchType type, IReadOnlyList<StatOverflow> overflows) =>
        string.Join(" ", overflows.Select(o => $"{Team(type, o.Team)}: {(o.Kind == StatKind.Goals ? "goller" : "asistler")} skordan {o.Excess} fazla."));

    public static string Problem(ApiResult result, MatchType type)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Error switch
        {
            { Code: "stats.exceeds_score", Overflows.Count: > 0 } error => Overflow(type, error.Overflows) + " Skoru ya da golleri düzelt.",
            { Code: "stats.exceeds_score" } => "Goller ya da asistler skoru aşıyor. Skoru ya da golleri düzelt.",
            { Code: "stats.score_required" } => "Önce skoru gir.",
            { Code: "stats.declaration_changed" } => "Sen bakarken bir oyuncu yazdığını değiştirdi. Liste yenilendi, bir daha bak.",
            { Code: "stats.already_approved" } => "Organizatör onayladı; artık değiştirilemez.",
            { Code: "stats.not_present" } => "Yalnızca “geldi” işaretlenen oyuncuların golü ve asisti olur.",
            { Code: "stats.not_declared" } => "Bu oyuncu henüz gol ve asist yazmadı.",
            { Code: "stats.window_closed" } => "Süre doldu; artık değiştirilemez.",
            _ => MatchText.Problem(result.Unreachable, result.Error),
        };
    }
}
