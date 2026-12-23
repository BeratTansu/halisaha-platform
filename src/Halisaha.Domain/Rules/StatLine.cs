using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Domain.Rules;

/// <summary>Bir oyuncunun bir maçtaki golü ve asisti (Dilim 30). 0–99; futbol sınırı değil, yazım sınırı.</summary>
public readonly record struct StatLine
{
    public int Goals { get; }

    public int Assists { get; }

    public StatLine(int goals, int assists)
    {
        StatsErrors.EnsureInRange(goals);
        StatsErrors.EnsureInRange(assists);
        (Goals, Assists) = (goals, assists);
    }
}

/// <summary>Maçın skoru: karma maçta A–B takımı, rakipli maçta biz–rakip.</summary>
public readonly record struct MatchScore
{
    public int A { get; }

    public int B { get; }

    public MatchScore(int a, int b)
    {
        StatsErrors.EnsureInRange(a);
        StatsErrors.EnsureInRange(b);
        (A, B) = (a, b);
    }

    public int Of(Team team) => team == Team.A ? A : B;

    /// <summary>Bu takım için sonuç.</summary>
    public MatchOutcome OutcomeFor(Team team) => (Of(team) - Of(team == Team.A ? Team.B : Team.A)) switch
    {
        > 0 => MatchOutcome.Won,
        0 => MatchOutcome.Drawn,
        _ => MatchOutcome.Lost,
    };
}

/// <summary>Bir takımın golleri ya da asistleri skorunu kaç aşıyor.</summary>
public sealed record StatOverflow(Team Team, StatKind Kind, int Excess);
