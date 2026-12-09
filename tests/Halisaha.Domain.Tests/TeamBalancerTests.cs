using System.Diagnostics;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Xunit.Abstractions;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 18: oyuncu gücü, takım dengeleme (tam arama) ve dengelemenin kuralı.</summary>
public sealed class TeamBalancerTests(ITestOutputHelper output)
{
    private static BalanceCandidate C(double strength, Position? position = Position.Midfielder, Team? current = null, Team? fixedTeam = null, bool guest = false) =>
        new(Guid.NewGuid(), guest, position, strength, current, fixedTeam);

    [Theory]
    [InlineData(4, null, 0, 4.0)]      // puanı yok: yalnızca seviye
    [InlineData(4, 2.0, 0, 4.0)]       // sayı sıfırsa ortalama yok sayılır
    [InlineData(4, 2.0, 3, 3.0)]       // üç puan = seviyenin ağırlığı: yarı yarıya
    [InlineData(1, 5.0, 1, 2.0)]       // tek puan kanıtı biraz kaydırır
    [InlineData(5, 1.0, 97, 1.12)]     // çok puan: ortalamaya yaklaşır
    public void Strength_BlendsTheSelfReportedLevelWithRatings_ByHowManyRatingsThereAre(int level, double? average, int count, double expected) =>
        Assert.Equal(expected, PlayerStrength.Of(level, average, count), precision: 6);

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Strength_RejectsALevelOutOfRange(int level) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PlayerStrength.Of(level, null, 0));

    [Fact]
    public void TwoStrongAndTwoWeak_EachTeamGetsOneOfEach()
    {
        var (strong1, strong2, weak1, weak2) = (C(5), C(5), C(1), C(1));

        var result = TeamBalancer.Balance(2, [strong1, strong2, weak1, weak2]);

        Assert.NotEqual(result.Teams[strong1.Id], result.Teams[strong2.Id]);
        Assert.NotEqual(result.Teams[weak1.Id], result.Teams[weak2.Id]);
        Assert.Equal((6.0, 6.0, 0), (result.StrengthA, result.StrengthB, result.DifferencePercent));
    }

    [Fact]
    public void Goalkeepers_AreSplit_EvenWhenThatCostsSomeStrength()
    {
        // Kaleciler bir arada: güç farkı 0 ama iki kaleci aynı takımda. Ayrı: fark 2. Kaleci kuralı kazanır.
        var (keeper5, keeper3) = (C(5, Position.Goalkeeper), C(3, Position.Goalkeeper));
        var (four1, four2) = (C(4), C(4));

        var result = TeamBalancer.Balance(2, [keeper5, keeper3, four1, four2]);

        Assert.NotEqual(result.Teams[keeper5.Id], result.Teams[keeper3.Id]);
        Assert.Equal((1, 1), (result.GoalkeepersA, result.GoalkeepersB));
    }

    [Fact]
    public void Lines_AreSpreadWhenStrengthIsEqual()
    {
        var defenders = new[] { C(3, Position.Defender), C(3, Position.Defender) };
        var forwards = new[] { C(3, Position.Forward), C(3, Position.Forward) };

        var result = TeamBalancer.Balance(2, [.. defenders, .. forwards]);

        Assert.NotEqual(result.Teams[defenders[0].Id], result.Teams[defenders[1].Id]);
    }

    [Fact]
    public void AnOddRoster_SplitsSevenIntoFourAndThree_AndTheSmallerTeamGetsTheStrongerPlayers()
    {
        var candidates = new[] { C(5), C(5), C(1), C(1), C(1), C(1), C(1) };

        var result = TeamBalancer.Balance(4, candidates);

        var sizes = result.Teams.Values.GroupBy(t => t).Select(g => g.Count()).Order().ToArray();
        Assert.Equal([3, 4], sizes);
        Assert.True(result.DifferencePercent <= 25, $"difference {result.DifferencePercent}%");
    }

    [Fact]
    public void TeamsStayEvenInNumbers_EvenWhenThreeAgainstOneWouldBeStrengthEqual()
    {
        // 2+2+2 = 6: üçe bir güç farkını sıfırlar ama halısahada 3'e 1 oynanmaz. Kapasite 4'e 4 olsa da 2'ye 2.
        var result = TeamBalancer.Balance(4, [C(2), C(2), C(2), C(6)]);

        Assert.Equal(2, result.Teams.Values.Count(t => t == Team.A));
        Assert.Equal(4, Math.Abs(result.StrengthA - result.StrengthB), precision: 9);
    }

    [Fact]
    public void AFixedGuest_StaysOnItsTeam_AndTheOthersFillAroundIt()
    {
        var guest = C(3, position: null, fixedTeam: Team.B, guest: true);
        var others = new[] { C(5), C(4), C(3) };

        var result = TeamBalancer.Balance(2, [guest, .. others]);

        Assert.Equal(Team.B, result.Teams[guest.Id]);
        Assert.Equal(2, result.Teams.Values.Count(t => t == Team.B));
        Assert.Equal(Team.A, result.Teams[others[0].Id]); // 5 + 3 karşısında 3 + 4: 5'li A'da olmalı (fark 1)
    }

    [Fact]
    public void FixedGuestsThatFillATeam_PushEveryMemberToTheOther()
    {
        var guests = new[] { C(3, null, fixedTeam: Team.A, guest: true), C(3, null, fixedTeam: Team.A, guest: true) };
        var members = new[] { C(5), C(1) };

        var result = TeamBalancer.Balance(2, [.. guests, .. members]);

        Assert.All(members, m => Assert.Equal(Team.B, result.Teams[m.Id]));
    }

    [Fact]
    public void WhenSplitsCostTheSame_TheOneThatMovesFewestPlayersWins()
    {
        var a1 = C(3, current: Team.A);
        var a2 = C(3, current: Team.A);
        var b1 = C(3, current: Team.B);
        var b2 = C(3, current: Team.B);

        var result = TeamBalancer.Balance(2, [b1, a1, b2, a2]);

        Assert.Equal(0, result.Moved);
        Assert.Equal((Team.A, Team.A, Team.B, Team.B), (result.Teams[a1.Id], result.Teams[a2.Id], result.Teams[b1.Id], result.Teams[b2.Id]));
    }

    [Fact]
    public void Moved_CountsEveryoneWhoseTeamChanges()
    {
        // İki güçlü A'da: biri B'ye geçmeli, bir zayıf da A'ya (2 kişi).
        var result = TeamBalancer.Balance(2, [C(5, current: Team.A), C(5, current: Team.A), C(1, current: Team.B), C(1, current: Team.B)]);

        Assert.Equal(2, result.Moved);
    }

    [Fact]
    public void TheSameRoster_GivesTheSameTeams()
    {
        var random = new Random(18);
        var candidates = Enumerable.Range(0, 12)
            .Select(i => C(1 + (random.NextDouble() * 4), (Position)(1 + (i % 4))))
            .ToList();

        var first = TeamBalancer.Balance(6, candidates);
        var second = TeamBalancer.Balance(6, candidates);

        Assert.Equal(first.Teams.OrderBy(p => p.Key), second.Teams.OrderBy(p => p.Key));
    }

    [Theory]
    [InlineData(1, 4, 4)]
    [InlineData(2, 9, 5)]
    [InlineData(3, 10, 5)]
    [InlineData(4, 12, 6)]
    [InlineData(5, 11, 6)]
    public void TheResult_IsTheTrueOptimum_SameAsTryingEveryAssignment(int seed, int count, int teamSize)
    {
        var random = new Random(seed);
        var candidates = Enumerable.Range(0, count)
            .Select(_ => C(Math.Round(1 + (random.NextDouble() * 4), 2), (Position)random.Next(1, 5), current: random.Next(2) == 0 ? Team.A : Team.B))
            .ToList();

        var result = TeamBalancer.Balance(teamSize, candidates);

        Assert.Equal(BruteForceBestCost(candidates, teamSize), CostOf(candidates, result.Teams), precision: 9);
    }

    [Fact]
    public void ElevenAsideFullRoster_FinishesQuickly()
    {
        var random = new Random(22);
        var candidates = Enumerable.Range(0, 22)
            .Select(i => C(1 + (random.NextDouble() * 4), (Position)(1 + (i % 4)), current: i % 2 == 0 ? Team.A : Team.B))
            .ToList();

        var cold = Stopwatch.StartNew();
        TeamBalancer.Balance(11, candidates); // ilk çağrı: JIT dahil (sunucunun ilk dengelemesi)
        cold.Stop();
        var watch = Stopwatch.StartNew();
        var result = TeamBalancer.Balance(11, candidates);
        watch.Stop();

        output.WriteLine($"11'e 11 tam arama: ilk {cold.ElapsedMilliseconds} ms, sonraki {watch.ElapsedMilliseconds} ms, fark %{result.DifferencePercent}");
        Assert.Equal(11, result.Teams.Values.Count(t => t == Team.A));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void DifferencePercent_IsOfTheStrongerTeam_Rounded()
    {
        Assert.Equal(3, new TeamBalance(new Dictionary<Guid, Team>(), 20, 20.6, 1, 1, 0).DifferencePercent); // 0,6 / 20,6 = %2,9
        Assert.Equal(0, new TeamBalance(new Dictionary<Guid, Team>(), 0, 0, 0, 0, 0).DifferencePercent);
    }

    [Fact]
    public void BadInput_IsAProgrammingError()
    {
        var one = C(3);
        Assert.Throws<ArgumentException>(() => TeamBalancer.Balance(2, [one, one]));
        Assert.Throws<ArgumentException>(() => TeamBalancer.Balance(1, [C(3), C(3), C(3)]));
        Assert.Throws<ArgumentException>(() => TeamBalancer.Balance(2, [C(3, fixedTeam: Team.A), C(3, fixedTeam: Team.A), C(3, fixedTeam: Team.A)]));
    }

    private static readonly Guid Mert = TestData.Mert;

    [Fact]
    public void Match_OnlyTheOrganizer_OfAnOpenMixedMatch_WithTwoMembers_CanBalance()
    {
        var match = TestData.OpenMatch(capacity: 14, externalPlayerCount: 0);
        Assert.Equal("lineup.balance_too_few", Assert.Throws<DomainException>(() => match.EnsureCanBalance(TestData.Organizer, TestData.Now)).Code);

        match.AddParticipant(Mert, TestData.Now);
        match.EnsureCanBalance(TestData.Organizer, TestData.Now);

        Assert.Equal("match.not_organizer", Assert.Throws<DomainException>(() => match.EnsureCanBalance(Mert, TestData.Now)).Code);
        Assert.Equal("match.started", Assert.Throws<DomainException>(() => match.EnsureCanBalance(TestData.Organizer, TestData.StartsAt)).Code);

        match.Cancel(TestData.Organizer, TestData.Now);
        Assert.Equal("match.not_open", Assert.Throws<DomainException>(() => match.EnsureCanBalance(TestData.Organizer, TestData.Now)).Code);
    }

    [Fact]
    public void Match_WithOpponent_CannotBalance()
    {
        var match = TestData.OpenMatch(capacity: 7, externalPlayerCount: 0, type: MatchType.WithOpponent);
        match.AddParticipant(Mert, TestData.Now);

        var error = Assert.Throws<DomainException>(() => match.EnsureCanBalance(TestData.Organizer, TestData.Now));

        Assert.Equal(("lineup.balance_mixed_only", DomainErrorKind.Conflict), (error.Code, error.Kind));
    }

    // Bağımsız kontrol: her kişiyi A ya da B'ye koyan bütün 2^n atamayı dener, aynı büyüklük kuralıyla.
    private static double BruteForceBestCost(IReadOnlyList<BalanceCandidate> candidates, int teamSize)
    {
        var n = candidates.Count;
        var best = double.MaxValue;
        var bestGap = int.MaxValue;
        for (var mask = 0; mask < 1 << n; mask++)
        {
            var sizeA = System.Numerics.BitOperations.PopCount((uint)mask);
            if (sizeA > teamSize || n - sizeA > teamSize)
            {
                continue;
            }

            var gap = Math.Abs((2 * sizeA) - n);
            var teams = candidates.Select((c, i) => (c.Id, Team: (mask & (1 << i)) != 0 ? Team.A : Team.B)).ToDictionary(p => p.Id, p => p.Team);
            var cost = CostOf(candidates, teams);
            if (gap < bestGap || (gap == bestGap && cost < best))
            {
                (best, bestGap) = (cost, gap);
            }
        }

        return best;
    }

    private static double CostOf(IReadOnlyList<BalanceCandidate> candidates, IReadOnlyDictionary<Guid, Team> teams)
    {
        double Sum(Team team) => candidates.Where(c => teams[c.Id] == team).Sum(c => c.Strength);
        int Count(Team team, Position position) => candidates.Count(c => teams[c.Id] == team && c.Position == position);

        return Math.Abs(Sum(Team.A) - Sum(Team.B))
            + (TeamBalancer.GoalkeeperWeight * Math.Abs(Count(Team.A, Position.Goalkeeper) - Count(Team.B, Position.Goalkeeper)))
            + (TeamBalancer.LineWeight * new[] { Position.Defender, Position.Midfielder, Position.Forward }
                .Sum(p => Math.Abs(Count(Team.A, p) - Count(Team.B, p))));
    }
}
