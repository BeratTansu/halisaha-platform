using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Rules;

/// <summary>Bir takımın dizilişi: kaleci hep bir; defans, orta saha, forvet sayıları. "3-2-1" diye okunur.</summary>
public sealed record Formation(int Defenders, int Midfielders, int Forwards)
{
    public int OutfieldPlayers => Defenders + Midfielders + Forwards;

    /// <summary>Bir hattın yer sayısı; kaleci hattı tek yerdir.</summary>
    public int SlotsFor(Position line) => line switch
    {
        Position.Goalkeeper => 1,
        Position.Defender => Defenders,
        Position.Midfielder => Midfielders,
        _ => Forwards,
    };

    public override string ToString() => $"{Defenders}-{Midfielders}-{Forwards}";
}

/// <summary>
/// Diziliş kataloğu (Dilim 15). Halısahada bilinen dizilişler takım büyüklüğüne göre; ilk sıradaki varsayılan. Organizatörün
/// diziliş seçmesi "Kadro düzeni" diliminde gelir; katalog o zaman da bu.
/// </summary>
public static class Formations
{
    private static readonly Dictionary<int, Formation[]> Catalog = new()
    {
        [4] = [new(2, 1, 1), new(1, 2, 1), new(1, 1, 2)],
        [5] = [new(2, 2, 1), new(3, 1, 1), new(2, 1, 2), new(1, 3, 1)],
        [6] = [new(3, 2, 1), new(2, 3, 1), new(2, 2, 2), new(3, 1, 2)],
        [7] = [new(3, 3, 1), new(3, 2, 2), new(2, 3, 2), new(4, 2, 1)],
        [8] = [new(3, 3, 2), new(4, 3, 1), new(3, 4, 1), new(4, 2, 2)],
        [9] = [new(4, 3, 2), new(3, 4, 2), new(4, 4, 1), new(3, 3, 3)],
        [10] = [new(4, 4, 2), new(4, 3, 3), new(3, 5, 2), new(4, 5, 1)],
    };

    /// <summary>
    /// Kalecisiyle <paramref name="teamSize"/> kişilik takımın dizilişleri. Katalogda olmayan büyüklükte (çok küçük ya da çok büyük)
    /// tek bir dengeli diziliş: oyuncular defanstan başlayarak üç hatta paylaştırılır.
    /// </summary>
    public static IReadOnlyList<Formation> For(int teamSize)
    {
        var outfield = Math.Max(teamSize - 1, 0);
        return Catalog.TryGetValue(outfield, out var known)
            ? known
            : [new Formation((outfield + 2) / 3, (outfield + 1) / 3, outfield / 3)];
    }
}

/// <summary>Yerleştirilecek kadro oyuncusu: kadro listesindeki sırası, tercih ettiği pozisyon, varsa atanmış takımı.</summary>
public sealed record LineupPlayer(int Index, Position Position, Team? Team);

/// <summary>
/// Sahada bir yer. <paramref name="PlayerIndex"/> kadro listesindeki oyuncu; <paramref name="IsExternal"/> dışarıdan gelen
/// (adı yok); ikisi de yoksa boş yer.
/// </summary>
public sealed record LineupSlot(Position Line, int? PlayerIndex, bool IsExternal)
{
    public bool IsEmpty => PlayerIndex is null && !IsExternal;
}

public sealed record TeamLineup(Team Team, Formation Formation, IReadOnlyList<LineupSlot> Slots);

/// <summary>
/// Kadronun sahadaki hâli. Karma maçta iki takım (A altta, B üstte); rakipli maçta yalnızca bizim takım ve
/// <paramref name="HasOpponent"/>: üst yarı rakibin, platform dışında, kimse dokunamaz.
/// </summary>
public sealed record Lineup(IReadOnlyList<TeamLineup> Teams, bool HasOpponent);

/// <summary>
/// Kadroyu sahaya dizer (Dilim 15, Berat'ın kararı: "ilk başta API yapsın, sonra organizatör"). Saklanmaz, her okumada
/// hesaplanır: kadro değişince sahası da değişir. Kural tek yerde: web ve mobil aynı sahayı görür; takım dengeleme (AI) ve
/// organizatörün elle düzeni geldiğinde yalnızca takım ataması buradan çıkıp <see cref="LineupPlayer.Team"/>'e geçer.
/// <list type="number">
/// <item>Takım: atanmış takımı olan orada kalır. Diğerleri kaleciden forvete, her pozisyonda kadro sırasıyla, o pozisyondan
/// daha az oyuncusu olan takıma; eşitse daha az kişili takıma; o da eşitse A'ya. Dolu takıma oyuncu gitmez.</item>
/// <item>Diziliş: katalogdaki dizilişlerden kendi pozisyonunda oynayan oyuncu sayısı en çok olan; eşitse katalog sırası.</item>
/// <item>Yer: önce herkes kendi hattına; hattı dolu olan en yakın boş hatta (eşit uzaklıkta geriye). Dışarıdan gelenler kalan
/// yerlere orta saha, defans, forvet, kale sırasıyla (kale boş kalırsa "kaleci lazım" görünsün diye en son).</item>
/// </list>
/// </summary>
public static class Lineups
{
    private static readonly Position[] Lines = [Position.Goalkeeper, Position.Defender, Position.Midfielder, Position.Forward];

    private static readonly Position[] ExternalFillOrder = [Position.Midfielder, Position.Defender, Position.Forward, Position.Goalkeeper];

    public static Lineup Arrange(MatchType type, int capacity, int externalPlayerCount, IReadOnlyList<LineupPlayer> players)
    {
        ArgumentNullException.ThrowIfNull(players);

        if (type == MatchType.WithOpponent)
        {
            // Rakipli maçta kapasite bizim takımın büyüklüğü; atanmış takım anlamsız, herkes bizim takımda.
            return new Lineup([Place(Team.A, capacity, players, externalPlayerCount)], HasOpponent: true);
        }

        var teamSize = capacity / 2;
        var (teamA, teamB) = SplitIntoTeams(teamSize, players);

        // Dışarıdan gelenler daha çok boş yeri olan takıma (eşitse A).
        int externalsA = 0, externalsB = 0;
        for (var i = 0; i < externalPlayerCount; i++)
        {
            if (teamSize - teamA.Count - externalsA >= teamSize - teamB.Count - externalsB)
            {
                externalsA++;
            }
            else
            {
                externalsB++;
            }
        }

        return new Lineup([Place(Team.A, teamSize, teamA, externalsA), Place(Team.B, teamSize, teamB, externalsB)], HasOpponent: false);
    }

    private static (List<LineupPlayer> A, List<LineupPlayer> B) SplitIntoTeams(int teamSize, IReadOnlyList<LineupPlayer> players)
    {
        var a = players.Where(p => p.Team == Team.A).ToList();
        var b = players.Where(p => p.Team == Team.B).ToList();

        foreach (var player in players.Where(p => p.Team is null).OrderBy(p => p.Position).ThenBy(p => p.Index))
        {
            var target = Choose(a, b, player.Position, teamSize);
            target.Add(player);
        }

        return (a, b);
    }

    private static List<LineupPlayer> Choose(List<LineupPlayer> a, List<LineupPlayer> b, Position position, int teamSize)
    {
        // Kapasite kadroyu zaten sınırlar; ikisi de doluysa (savunma amaçlı) daha az kişili takım: kimse sahadan düşmez.
        if (a.Count >= teamSize && b.Count < teamSize)
        {
            return b;
        }

        if (b.Count >= teamSize && a.Count < teamSize)
        {
            return a;
        }

        var samePositionA = a.Count(p => p.Position == position);
        var samePositionB = b.Count(p => p.Position == position);

        if (samePositionA != samePositionB)
        {
            return samePositionA < samePositionB ? a : b;
        }

        return b.Count < a.Count ? b : a;
    }

    private static TeamLineup Place(Team team, int teamSize, IReadOnlyList<LineupPlayer> players, int externals)
    {
        // Kadro kapasiteyi aşamaz; yine de aşarsa saha büyür, oyuncu kaybolmaz.
        var size = Math.Max(teamSize, players.Count + externals);
        var formation = Best(Formations.For(size), players);

        var free = Lines.ToDictionary(line => line, formation.SlotsFor);
        var placed = Lines.ToDictionary(line => line, _ => new List<LineupSlot>());
        var misfits = new List<LineupPlayer>();

        foreach (var player in players.OrderBy(p => p.Index))
        {
            if (free[player.Position] > 0)
            {
                free[player.Position]--;
                placed[player.Position].Add(new LineupSlot(player.Position, player.Index, IsExternal: false));
            }
            else
            {
                misfits.Add(player);
            }
        }

        foreach (var player in misfits)
        {
            var line = Nearest(player.Position, free);
            free[line]--;
            placed[line].Add(new LineupSlot(line, player.Index, IsExternal: false));
        }

        for (var i = 0; i < externals; i++)
        {
            var line = ExternalFillOrder.FirstOrDefault(l => free[l] > 0, Position.Midfielder);
            free[line] = Math.Max(free[line] - 1, 0);
            placed[line].Add(new LineupSlot(line, PlayerIndex: null, IsExternal: true));
        }

        foreach (var line in Lines)
        {
            for (var i = 0; i < free[line]; i++)
            {
                placed[line].Add(new LineupSlot(line, PlayerIndex: null, IsExternal: false));
            }
        }

        return new TeamLineup(team, formation, [.. Lines.SelectMany(line => placed[line])]);
    }

    private static Formation Best(IReadOnlyList<Formation> candidates, IReadOnlyList<LineupPlayer> players)
    {
        var best = candidates[0];
        var bestScore = -1;

        foreach (var candidate in candidates)
        {
            var score = Lines.Sum(line => Math.Min(players.Count(p => p.Position == line), candidate.SlotsFor(line)));
            if (score > bestScore)
            {
                (best, bestScore) = (candidate, score);
            }
        }

        return best;
    }

    /// <summary>Hattı dolu oyuncu için en yakın boş hat; eşit uzaklıkta geriye (kaleye doğru). Boş hat yoksa (saha büyüdüyse) kendi hattı.</summary>
    private static Position Nearest(Position own, Dictionary<Position, int> free)
    {
        for (var distance = 1; distance < Lines.Length; distance++)
        {
            foreach (var line in new[] { own - distance, own + distance })
            {
                if (Enum.IsDefined(line) && free[line] > 0)
                {
                    return line;
                }
            }
        }

        return own;
    }
}
