using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Takım dengelemenin ölçütleri, önem sırasıyla (Dilim 24, karar 31). Ağırlıklar 5, 4, 3, 2, 1. Saklanmaz: sırası değişebilir.
/// </summary>
public enum BalanceCriterion { Strength = 1, PositionFit = 2, LineMatchup = 3, AttributeBalance = 4, Variety = 5 }

/// <summary>Bir oyuncunun beş saha özelliği (1–5). Kalecilik dengelemede ayrıca kullanılmaz: kaleci yeri güçle ve pozisyonla gelir.</summary>
public sealed record BalanceAttributes(double Pace, double Shooting, double Passing, double Technique, double Defending)
{
    /// <summary>Her özelliği aynı değerde: profil sorularını cevaplamamış oyuncu ya da +1 (özellikleri seviyesine eşit).</summary>
    public static BalanceAttributes Uniform(double value) => new(value, value, value, value, value);

    /// <summary>
    /// Profil sorularından gelen özellikler (<paramref name="assessed"/>; cevaplanmadıysa hepsi seviyeye eşit) ile maçlarda alınan
    /// özellik puanlarının karışımı, gücün kuralıyla (<see cref="PlayerStrength"/>): <c>(n · ortalama + k · profil) / (n + k)</c>.
    /// Hiç puanı olmayan özellik profildeki değerinde kalır; puan çoğaldıkça kanıt öne geçer.
    /// </summary>
    public static BalanceAttributes Blend(IReadOnlyList<AttributeScore> assessed, IReadOnlyList<AttributeEvidence> ratings)
    {
        ArgumentNullException.ThrowIfNull(assessed);
        ArgumentNullException.ThrowIfNull(ratings);
        var fallback = assessed.Count == 0 ? MatchRules.ProvisionalSkillLevel : assessed.Average(a => a.Value);

        double Of(PlayerAttribute attribute)
        {
            var prior = assessed.FirstOrDefault(a => a.Attribute == attribute)?.Value ?? fallback;
            var evidence = ratings.FirstOrDefault(r => r.Attribute == attribute);
            return evidence is { Count: > 0 } e
                ? ((e.Count * e.Average) + (PlayerStrength.PriorWeight * prior)) / (e.Count + PlayerStrength.PriorWeight)
                : prior;
        }

        return new BalanceAttributes(
            Of(PlayerAttribute.Pace), Of(PlayerAttribute.Shooting), Of(PlayerAttribute.Passing), Of(PlayerAttribute.Technique), Of(PlayerAttribute.Defending));
    }

    internal double this[int index] => index switch
    {
        0 => Pace,
        1 => Shooting,
        2 => Passing,
        3 => Technique,
        _ => Defending,
    };

    internal const int Count = 5;
}

/// <summary>Bir özellik için maçlarda alınan puanlar: kaç tane ve ortalaması (Dilim 22'nin özellik puanları).</summary>
public sealed record AttributeEvidence(PlayerAttribute Attribute, int Count, double Average);

/// <summary>Oyuncunun yakın geçmişte oynadığı bir yer (oynanan dizilişten, Dilim 22): hat ve hattın hangi tarafı.</summary>
public sealed record PlayedSpot(Position Line, PlayingSide Side);

/// <summary>
/// Dengelemeye giren biri. <paramref name="Primary"/> yalnızca pozisyonu söylenmemiş +1'de boş. <paramref name="Strength"/>:
/// <see cref="PlayerStrength"/>. <paramref name="RecentSpots"/>: son maçlarda oynadığı yerler (alıştığı yer biraz daha uygun).
/// <paramref name="CurrentTeam"/>: şu anki sahadaki takımı ("kaç kişi takım değiştiriyor"). <paramref name="FixedTeam"/>:
/// dokunulmayan takım (organizatörün yerleştirdiği, seviyesi verilmemiş +1, karar 18-3).
/// </summary>
public sealed record BalancePlayer(
    Guid Id,
    bool IsGuest,
    Position? Primary,
    Position? Secondary,
    PlayingSide Side,
    double Strength,
    BalanceAttributes Attributes,
    IReadOnlyList<PlayedSpot> RecentSpots,
    Team? CurrentTeam = null,
    Team? FixedTeam = null);

/// <summary>İki oyuncunun son maçlarda kaç kez aynı takımda oynadığı (çeşitlilik ölçütü).</summary>
public sealed record RecentTeammates(Guid First, Guid Second, int Count);

/// <summary>
/// Dengeleme problemi: takım büyüklüğü (kalecisiyle), kadro, yakın geçmişteki takım arkadaşlıkları ve organizatörün seçtiği
/// dizilişler. Diziliş seçilmemişse (<c>null</c>) dengeleme kataloğdan seçer (karar 31: dizilişi de algoritma kurar).
/// </summary>
public sealed record BalanceProblem(
    int TeamSize,
    IReadOnlyList<BalancePlayer> Players,
    IReadOnlyList<RecentTeammates> Teammates,
    Formation? FormationA = null,
    Formation? FormationB = null);

/// <summary>
/// Bir çözüm: iki takımın dizilişi ve sahadaki yerler. <paramref name="Slots"/> 2 × takım büyüklüğü uzunlukta: önce A sonra B;
/// her takımda kaleden forvete, her hatta soldan sağa (<see cref="TeamLineup.Slots"/> ile aynı sıra). Boş yer <c>null</c>.
/// </summary>
public sealed record BalanceArrangement(Formation FormationA, Formation FormationB, IReadOnlyList<Guid?> Slots)
{
    public Team TeamOf(Guid playerId)
    {
        var index = Slots.ToList().IndexOf(playerId);
        return index < 0 ? throw new ArgumentException("The player is not placed.", nameof(playerId))
            : index < Slots.Count / 2 ? Team.A : Team.B;
    }

    /// <summary>Herkesin yeri, kadro düzeninin diliyle (takım, hat, hattaki sıra): önerinin sahası bundan kurulur.</summary>
    public IReadOnlyList<(Guid Id, Team Team, Position Line, int Order)> Placements()
    {
        var teamSize = Slots.Count / 2;
        var placements = new List<(Guid, Team, Position, int)>();
        for (var s = 0; s < Slots.Count; s++)
        {
            if (Slots[s] is not { } id)
            {
                continue;
            }

            var team = s < teamSize ? Team.A : Team.B;
            var (line, order) = SpotOf(team == Team.A ? FormationA : FormationB, s % teamSize);
            placements.Add((id, team, line, order));
        }

        return placements;
    }

    /// <summary>
    /// Kurulmuş bir sahadan çözüm (elle değiştirilmiş taslağı puanlamak için). <paramref name="idOf"/> yerdeki kişinin kimliği,
    /// boş yer için <c>null</c>. Karma maçın iki takımı gerekir.
    /// </summary>
    public static BalanceArrangement From(Lineup lineup, Func<LineupSlot, Guid?> idOf)
    {
        ArgumentNullException.ThrowIfNull(lineup);
        ArgumentNullException.ThrowIfNull(idOf);
        var a = lineup.Teams.Single(t => t.Team == Team.A);
        var b = lineup.Teams.Single(t => t.Team == Team.B);
        return new BalanceArrangement(a.Formation, b.Formation, [.. a.Slots.Select(idOf), .. b.Slots.Select(idOf)]);
    }

    private static (Position Line, int Order) SpotOf(Formation formation, int index)
    {
        if (index == 0)
        {
            return (Position.Goalkeeper, 0);
        }

        index--;
        foreach (var line in new[] { Position.Defender, Position.Midfielder, Position.Forward })
        {
            if (index < formation.SlotsFor(line))
            {
                return (line, index);
            }

            index -= formation.SlotsFor(line);
        }

        throw new ArgumentOutOfRangeException(nameof(index), "The formation has fewer slots.");
    }
}

/// <summary>Bir ölçütün sonucu: maliyet 0 (kusursuz) … 1 (en kötü) ve ekranda gösterilen puan 0–100.</summary>
public sealed record CriterionScore(BalanceCriterion Criterion, int Weight, double Cost)
{
    public int Score => (int)Math.Round(100 * (1 - Cost), MidpointRounding.AwayFromZero);
}

/// <summary>Dengenin puanı: 100 · (1 − ağırlıklı maliyet). Ölçütler önem sırasıyla (karar 25-2 A: tek satır, açılınca beş satır).</summary>
public sealed record BalanceScore(double Cost, IReadOnlyList<CriterionScore> Criteria)
{
    public int Total => (int)Math.Round(100 * (1 - Cost), MidpointRounding.AwayFromZero);
}

/// <summary>
/// Dengenin ölçütleri ve puanı (Dilim 25, karar 31). Her ölçüt 0..1 arası bir maliyet; toplam maliyet ağırlıklı ortalama.
/// Kural tek yerde: önizleme, elle değişiklikten sonraki puan ve deneyler aynı hesabı kullanır.
/// <list type="number">
/// <item>Güç: |A gücü − B gücü| / takım büyüklüğü. Oyuncu başına bir seviyelik fark tam maliyet.</item>
/// <item>Pozisyon uyumu: oyuncu başına ortalama. Kendi hattı 0, ikinci pozisyonu <see cref="SecondaryCost"/>, pozisyonu
/// bilinmeyen +1 <see cref="UnknownCost"/>, komşu hat <see cref="AdjacentCost"/>, gerisi 1. Kaleye kaleci olmayan ya da sahaya
/// kaleci 1. Yanlış taraf +<see cref="WrongSideCost"/>, son maçlarda oynadığı yer −<see cref="FamiliarSpotBonus"/>.</item>
/// <item>Hat eşleşmesi: A'nın hücumu B'nin defansına karşı ne kadar üstünse B'nin hücumu da A'nın defansına karşı o kadar üstün
/// olmalı. Hücum = forvetlerin (hız + şut) / 2 ortalaması, defans = defansların (defans + hız) / 2 ortalaması.
/// Maliyet = |üstünlükA − üstünlükB| / <see cref="MatchupScale"/>.</item>
/// <item>Özellik dengesi: saha oyuncularının beş özelliğinde iki takımın ortalama farkı (bir puanlık fark tam maliyet).</item>
/// <item>Çeşitlilik: son maçlarda aynı takımda oynamış çiftlerin yine aynı takıma düşen payı.</item>
/// </list>
/// Boş yer maliyete girmez. Boş kale bilerek ucuz: kaleci yoksa kale boş kalır ve sahada "kaleci lazım" görünür (Dilim 15).
/// </summary>
public static class BalanceCriteria
{
    public const double SecondaryCost = 0.4;
    public const double UnknownCost = 0.3;
    public const double AdjacentCost = 0.7;
    public const double WrongSideCost = 0.2;
    public const double FamiliarSpotBonus = 0.15;
    public const double MatchupScale = 2;

    /// <summary>Hücumcusu ya da defansçısı olmayan takımın o hattı ölçeğin ortasında sayılır (1–5 → 3).</summary>
    public const double NeutralLine = 3;

    public static readonly IReadOnlyList<(BalanceCriterion Criterion, int Weight)> Weights =
    [
        (BalanceCriterion.Strength, 5),
        (BalanceCriterion.PositionFit, 4),
        (BalanceCriterion.LineMatchup, 3),
        (BalanceCriterion.AttributeBalance, 2),
        (BalanceCriterion.Variety, 1),
    ];

    public static BalanceScore Evaluate(BalanceProblem problem, BalanceArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        var compiled = CompiledProblem.Of(problem);
        var slots = compiled.Encode(arrangement);
        var formationA = compiled.IndexOf(Team.A, arrangement.FormationA);
        var formationB = compiled.IndexOf(Team.B, arrangement.FormationB);
        return compiled.Score(formationA, formationB, slots);
    }

    /// <summary>Pozisyon uyumunun tek oyuncuya düşen maliyeti (0..1).</summary>
    public static double FitCost(BalancePlayer player, Position line, PlayingSide side)
    {
        ArgumentNullException.ThrowIfNull(player);
        double cost;
        if (line == Position.Goalkeeper)
        {
            cost = player.Primary == Position.Goalkeeper ? 0 : player.Secondary == Position.Goalkeeper ? SecondaryCost : 1;
        }
        else if (player.Primary is not { } primary)
        {
            cost = UnknownCost;
        }
        else if (primary == line)
        {
            cost = 0;
        }
        else if (player.Secondary == line)
        {
            cost = SecondaryCost;
        }
        else if (primary == Position.Goalkeeper)
        {
            cost = 1;
        }
        else
        {
            cost = Math.Abs((int)primary - (int)line) == 1 ? AdjacentCost : 1;
        }

        if (line != Position.Goalkeeper && player.Side != PlayingSide.Any && side != PlayingSide.Center && side != player.Side)
        {
            cost += WrongSideCost;
        }

        if (player.RecentSpots.Contains(new PlayedSpot(line, side)))
        {
            cost -= FamiliarSpotBonus;
        }

        return Math.Clamp(cost, 0, 1);
    }
}

/// <summary>
/// Problemin hızlı hâli: genetik algoritma bir istekte on binlerce çözüm puanlar, bu yüzden her şey önceden dizilere çevrilir.
/// Çözüm bir tamsayı dizisi: yer → oyuncu sırası; oyuncu sayısından büyük ya da eşit değer boş yer.
/// </summary>
internal sealed class CompiledProblem
{
    private const int LineSideCount = 5 * 4; // hat 1..4 × taraf 0..3

    private readonly double[] weights;

    private CompiledProblem(BalanceProblem problem, double[] weights)
    {
        this.weights = weights;
        Problem = problem;
        TeamSize = problem.TeamSize;
        var players = problem.Players;
        PlayerCount = players.Count;
        Strength = players.Select(p => p.Strength).ToArray();
        Attributes = new double[PlayerCount, BalanceAttributes.Count];
        Fit = new double[PlayerCount, LineSideCount];
        IsKeeper = players.Select(p => p.Primary == Position.Goalkeeper).ToArray();
        Fixed = players.Select(p => p.FixedTeam is { } team ? (int)team : 0).ToArray();
        for (var p = 0; p < PlayerCount; p++)
        {
            for (var a = 0; a < BalanceAttributes.Count; a++)
            {
                Attributes[p, a] = players[p].Attributes[a];
            }

            foreach (var line in Enum.GetValues<Position>())
            {
                foreach (var side in Enum.GetValues<PlayingSide>())
                {
                    Fit[p, Key(line, side)] = BalanceCriteria.FitCost(players[p], line, side);
                }
            }
        }

        var index = players.Select((p, i) => (p.Id, i)).ToDictionary(x => x.Id, x => x.i);
        Teammates = new double[PlayerCount, PlayerCount];
        foreach (var pair in problem.Teammates)
        {
            if (pair.Count <= 0 || pair.First == pair.Second
                || !index.TryGetValue(pair.First, out var first) || !index.TryGetValue(pair.Second, out var second))
            {
                continue;
            }

            Teammates[first, second] += pair.Count;
            Teammates[second, first] += pair.Count;
            TotalTeammates += pair.Count;
        }

        FormationsA = problem.FormationA is { } chosenA ? [chosenA] : Formations.For(TeamSize);
        FormationsB = problem.FormationB is { } chosenB ? [chosenB] : Formations.For(TeamSize);
        LayoutA = FormationsA.Select(f => Layout.Of(Team.A, f)).ToArray();
        LayoutB = FormationsB.Select(f => Layout.Of(Team.B, f)).ToArray();
    }

    public BalanceProblem Problem { get; }

    public int TeamSize { get; }

    public int PlayerCount { get; }

    public int SlotCount => 2 * TeamSize;

    public double[] Strength { get; }

    public double[,] Attributes { get; }

    public double[,] Fit { get; }

    public bool[] IsKeeper { get; }

    /// <summary>0 serbest, 1 A, 2 B.</summary>
    public int[] Fixed { get; }

    public double[,] Teammates { get; }

    public double TotalTeammates { get; }

    public IReadOnlyList<Formation> FormationsA { get; }

    public IReadOnlyList<Formation> FormationsB { get; }

    private Layout[] LayoutA { get; }

    private Layout[] LayoutB { get; }

    /// <summary>
    /// <paramref name="weights"/>: yalnızca deneyler için (Dilim 25 Parti 2: ağırlık duyarlılığı, hat eşleşmesi olmadan kesin
    /// yöntemle karşılaştırma). Ürün hep <see cref="BalanceCriteria.Weights"/>'i kullanır.
    /// </summary>
    public static CompiledProblem Of(BalanceProblem problem, IReadOnlyList<double>? weights = null)
    {
        ArgumentNullException.ThrowIfNull(problem);
        ArgumentOutOfRangeException.ThrowIfLessThan(problem.TeamSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(problem.TeamSize, MatchRules.MaxTeamSize);
        ArgumentNullException.ThrowIfNull(problem.Players);
        ArgumentNullException.ThrowIfNull(problem.Teammates);
        if (problem.Players.Count > 2 * problem.TeamSize)
        {
            throw new ArgumentException("More players than the two teams can hold.", nameof(problem));
        }

        if (problem.Players.Select(p => p.Id).Distinct().Count() != problem.Players.Count)
        {
            throw new ArgumentException("Every player must appear once.", nameof(problem));
        }

        foreach (var team in new[] { Team.A, Team.B })
        {
            if (problem.Players.Count(p => p.FixedTeam == team) > problem.TeamSize)
            {
                throw new ArgumentException($"More fixed players in team {team} than it can hold.", nameof(problem));
            }
        }

        foreach (var formation in new[] { problem.FormationA, problem.FormationB })
        {
            if (formation is not null && formation.OutfieldPlayers != problem.TeamSize - 1)
            {
                throw new ArgumentException($"Formation {formation} does not fit a team of {problem.TeamSize}.", nameof(problem));
            }
        }

        return new CompiledProblem(problem, WeightsOf(weights));
    }

    private static double[] WeightsOf(IReadOnlyList<double>? weights)
    {
        if (weights is null)
        {
            return [.. BalanceCriteria.Weights.Select(w => (double)w.Weight)];
        }

        if (weights.Count != BalanceCriteria.Weights.Count || weights.Any(w => w < 0 || double.IsNaN(w) || double.IsInfinity(w)) || weights.Sum() <= 0)
        {
            throw new ArgumentException("One non-negative weight per criterion, not all zero.", nameof(weights));
        }

        return [.. weights];
    }

    public static int Key(Position line, PlayingSide side) => ((int)line * 4) + (int)side;

    public bool IsEmpty(int value) => value >= PlayerCount;

    public int IndexOf(Team team, Formation formation)
    {
        var index = (team == Team.A ? FormationsA : FormationsB).ToList().IndexOf(formation);
        return index >= 0 ? index : throw new ArgumentException($"Formation {formation} is not allowed for team {team}.", nameof(formation));
    }

    public int[] Encode(BalanceArrangement arrangement)
    {
        if (arrangement.Slots.Count != SlotCount)
        {
            throw new ArgumentException($"An arrangement needs {SlotCount} slots.", nameof(arrangement));
        }

        var index = Problem.Players.Select((p, i) => (p.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var slots = new int[SlotCount];
        var nextEmpty = PlayerCount;
        var seen = new HashSet<int>();
        for (var s = 0; s < SlotCount; s++)
        {
            if (arrangement.Slots[s] is not { } id)
            {
                slots[s] = nextEmpty++;
                continue;
            }

            if (!index.TryGetValue(id, out var player) || !seen.Add(player))
            {
                throw new ArgumentException("Every slot must hold a different player of the problem.", nameof(arrangement));
            }

            slots[s] = player;
        }

        if (seen.Count != PlayerCount)
        {
            throw new ArgumentException("Every player must be placed.", nameof(arrangement));
        }

        return slots;
    }

    public BalanceArrangement Decode(int formationA, int formationB, int[] slots) => new(
        FormationsA[formationA],
        FormationsB[formationB],
        slots.Select(v => IsEmpty(v) ? (Guid?)null : Problem.Players[v].Id).ToArray());

    public BalanceScore Score(int formationA, int formationB, int[] slots)
    {
        var costs = Costs(formationA, formationB, slots);
        var criteria = BalanceCriteria.Weights
            .Select((w, i) => new CriterionScore(w.Criterion, w.Weight, costs[i]))
            .ToList();
        return new BalanceScore(Total(costs), criteria);
    }

    public double Cost(int formationA, int formationB, int[] slots) => Total(Costs(formationA, formationB, slots));

    private double Total(double[] costs)
    {
        var sum = 0.0;
        var total = 0.0;
        for (var i = 0; i < costs.Length; i++)
        {
            sum += weights[i] * costs[i];
            total += weights[i];
        }

        return sum / total;
    }

    /// <summary>Beş ölçütün maliyeti, önem sırasıyla (NSGA-II deneyi bunları ayrı amaçlar olarak kullanır).</summary>
    public double[] Costs(int formationA, int formationB, int[] slots)
    {
        var n = TeamSize;
        var layoutA = LayoutA[formationA];
        var layoutB = LayoutB[formationB];

        double strengthA = 0, strengthB = 0, fit = 0;
        var placed = 0;
        Span<double> attackSum = stackalloc double[2];
        Span<int> attackCount = stackalloc int[2];
        Span<double> defenceSum = stackalloc double[2];
        Span<int> defenceCount = stackalloc int[2];
        Span<double> attributeSum = stackalloc double[2 * BalanceAttributes.Count];
        Span<int> fieldCount = stackalloc int[2];

        for (var s = 0; s < 2 * n; s++)
        {
            var p = slots[s];
            if (IsEmpty(p))
            {
                continue;
            }

            var team = s < n ? 0 : 1;
            var layout = team == 0 ? layoutA : layoutB;
            var k = s - (team * n);
            var line = layout.Lines[k];
            placed++;
            fit += Fit[p, Key(line, layout.Sides[k])];
            if (team == 0)
            {
                strengthA += Strength[p];
            }
            else
            {
                strengthB += Strength[p];
            }

            if (line == Position.Goalkeeper)
            {
                continue;
            }

            fieldCount[team]++;
            for (var a = 0; a < BalanceAttributes.Count; a++)
            {
                attributeSum[(team * BalanceAttributes.Count) + a] += Attributes[p, a];
            }

            if (line == Position.Forward)
            {
                attackSum[team] += (Attributes[p, 0] + Attributes[p, 1]) / 2;
                attackCount[team]++;
            }
            else if (line == Position.Defender)
            {
                defenceSum[team] += (Attributes[p, 4] + Attributes[p, 0]) / 2;
                defenceCount[team]++;
            }
        }

        var costs = new double[5];
        costs[0] = Math.Min(1, Math.Abs(strengthA - strengthB) / n);
        costs[1] = placed == 0 ? 0 : fit / placed;

        double Mean(Span<double> sum, Span<int> count, int team) =>
            count[team] == 0 ? BalanceCriteria.NeutralLine : sum[team] / count[team];
        var edgeA = Mean(attackSum, attackCount, 0) - Mean(defenceSum, defenceCount, 1);
        var edgeB = Mean(attackSum, attackCount, 1) - Mean(defenceSum, defenceCount, 0);
        costs[2] = Math.Min(1, Math.Abs(edgeA - edgeB) / BalanceCriteria.MatchupScale);

        if (fieldCount[0] > 0 && fieldCount[1] > 0)
        {
            var total = 0.0;
            for (var a = 0; a < BalanceAttributes.Count; a++)
            {
                var gap = (attributeSum[a] / fieldCount[0]) - (attributeSum[BalanceAttributes.Count + a] / fieldCount[1]);
                total += Math.Min(1, Math.Abs(gap));
            }

            costs[3] = total / BalanceAttributes.Count;
        }

        if (TotalTeammates > 0)
        {
            var together = 0.0;
            for (var team = 0; team < 2; team++)
            {
                for (var i = team * n; i < (team + 1) * n; i++)
                {
                    for (var j = i + 1; j < (team + 1) * n; j++)
                    {
                        if (!IsEmpty(slots[i]) && !IsEmpty(slots[j]))
                        {
                            together += Teammates[slots[i], slots[j]];
                        }
                    }
                }
            }

            costs[4] = together / TotalTeammates;
        }

        return costs;
    }

    /// <summary>Bir dizilişte her yerin hattı ve tarafı (takımın kendi solu-sağı, <see cref="PlayedRoles"/>).</summary>
    private sealed record Layout(Position[] Lines, PlayingSide[] Sides)
    {
        public static Layout Of(Team team, Formation formation)
        {
            var lines = new List<Position>();
            var sides = new List<PlayingSide>();
            foreach (var line in new[] { Position.Goalkeeper, Position.Defender, Position.Midfielder, Position.Forward })
            {
                var count = formation.SlotsFor(line);
                for (var order = 0; order < count; order++)
                {
                    lines.Add(line);
                    sides.Add(line == Position.Goalkeeper ? PlayingSide.Center : PlayedRoles.SideOf(team, formation, line, order));
                }
            }

            return new Layout([.. lines], [.. sides]);
        }
    }
}
