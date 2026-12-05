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

    /// <summary>"3-2-1" → diziliş (Dilim 16: organizatörün seçimi böyle gelir ve saklanır). Biçim bozuksa false.</summary>
    public static bool TryParse(string? text, out Formation formation)
    {
        formation = new Formation(0, 0, 0);
        var parts = text?.Split('-');
        if (parts is not { Length: 3 }
            || !int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var defenders)
            || !int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var midfielders)
            || !int.TryParse(parts[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var forwards))
        {
            return false;
        }

        formation = new Formation(defenders, midfielders, forwards);
        return true;
    }
}

/// <summary>
/// Diziliş kataloğu (Dilim 15). Halısahada bilinen dizilişler takım büyüklüğüne göre; ilk sıradaki varsayılan. Organizatör
/// (Dilim 16) yalnızca bu listeden seçer.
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

    /// <summary>Bu büyüklükteki takım için katalogda mı (organizatörün seçimi ve kapasite değişince saklı seçim).</summary>
    public static bool Fits(Formation formation, int teamSize) => For(teamSize).Contains(formation);
}

/// <summary>
/// Yerleştirilecek kadro oyuncusu: kadro listesindeki sırası, tercih ettiği pozisyon ve organizatörün (ya da takım dengelemenin)
/// koyduğu yer: takım; hat ve hattaki sıra (Dilim 16). Hepsi boşsa yerini kural seçer.
/// </summary>
public sealed record LineupPlayer(int Index, Position Position, Team? Team, Position? Line = null, int? Order = null);

/// <summary>
/// Sahada bir yer. <paramref name="PlayerIndex"/> kadro listesindeki oyuncu; <paramref name="IsExternal"/> dışarıdan gelen
/// (adı yok); ikisi de yoksa boş yer.
/// </summary>
public sealed record LineupSlot(Position Line, int? PlayerIndex, bool IsExternal)
{
    public bool IsEmpty => PlayerIndex is null && !IsExternal;
}

/// <summary>Bir takımın sahası. <paramref name="Slots"/> kaleden forvete, her hatta soldan sağa; hattaki sırası = yerin "order"ı.</summary>
public sealed record TeamLineup(Team Team, Formation Formation, IReadOnlyList<LineupSlot> Slots);

/// <summary>
/// Kadronun sahadaki hâli. Karma maçta iki takım (A altta, B üstte); rakipli maçta yalnızca bizim takım ve
/// <paramref name="HasOpponent"/>: üst yarı rakibin, platform dışında, kimse dokunamaz. <paramref name="IsManual"/> (Dilim 16):
/// organizatör bir şey yerleştirdi ya da diziliş seçti. <paramref name="Formations"/>: bu takım büyüklüğünün kataloğu (seçenekler).
/// </summary>
public sealed record Lineup(IReadOnlyList<TeamLineup> Teams, bool HasOpponent, bool IsManual, IReadOnlyList<Formation> Formations);

/// <summary>
/// Kadroyu sahaya dizer (Dilim 15; Dilim 16'da organizatörün düzeni). Saha saklanmaz, her okumada hesaplanır; saklanan yalnızca
/// organizatörün kararları: takım, hat, hattaki sıra ve takımın dizilişi. Kural tek yerde: web ve mobil aynı sahayı görür.
/// <list type="number">
/// <item>Takım: atanmış takımı olan orada kalır. Diğerleri kaleciden forvete, her pozisyonda kadro sırasıyla, o pozisyondan
/// daha az oyuncusu olan takıma; eşitse daha az kişili takıma; o da eşitse A'ya. Dolu takıma oyuncu gitmez.</item>
/// <item>Diziliş: organizatör seçtiyse ve bu büyüklüğün kataloğundaysa o; değilse kendi pozisyonunda oynayan oyuncu sayısı en
/// çok olan; eşitse katalog sırası.</item>
/// <item>Yer: önce organizatörün koyduğu yer (hat + sıra; yer hâlâ varsa ve boşsa). Sonra diğerleri kendi hattına
/// (organizatör hat verdiyse o hat, yoksa tercih ettiği pozisyon); hattı dolu olan en yakın boş hatta (eşit uzaklıkta geriye).
/// Dışarıdan gelenler kalan yerlere orta saha, defans, forvet, kale sırasıyla (kale boş kalırsa "kaleci lazım" görünsün diye en son).
/// Böylece yeni gelen oyuncu, organizatörün düzenini bozmadan boş bir yere oturur (karar V2).</item>
/// </list>
/// </summary>
public static class Lineups
{
    private static readonly Position[] Lines = [Position.Goalkeeper, Position.Defender, Position.Midfielder, Position.Forward];

    private static readonly Position[] ExternalFillOrder = [Position.Midfielder, Position.Defender, Position.Forward, Position.Goalkeeper];

    public static Lineup Arrange(
        MatchType type, int capacity, int externalPlayerCount, IReadOnlyList<LineupPlayer> players,
        Formation? formationA = null, Formation? formationB = null)
    {
        ArgumentNullException.ThrowIfNull(players);

        var teamSize = MatchSizes.TeamSizeOf(type, capacity);
        var isManual = formationA is not null || formationB is not null || players.Any(p => p.Team is not null || p.Line is not null);

        if (type == MatchType.WithOpponent)
        {
            // Rakipli maçta herkes bizim takımda; atanmış takım anlamsız.
            return new Lineup([Place(Team.A, teamSize, players, externalPlayerCount, formationA)], HasOpponent: true, isManual, Formations.For(teamSize));
        }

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

        return new Lineup(
            [Place(Team.A, teamSize, teamA, externalsA, formationA), Place(Team.B, teamSize, teamB, externalsB, formationB)],
            HasOpponent: false, isManual, Formations.For(teamSize));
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

    private static TeamLineup Place(Team team, int teamSize, IReadOnlyList<LineupPlayer> players, int externals, Formation? chosen)
    {
        // Kadro kapasiteyi aşamaz; yine de aşarsa saha büyür, oyuncu kaybolmaz.
        var size = Math.Max(teamSize, players.Count + externals);
        var formation = chosen is not null && Formations.Fits(chosen, size) ? chosen : Best(Formations.For(size), players);

        // Her hat soldan sağa yerler; null = boş.
        var lines = Lines.ToDictionary(line => line, line => new List<LineupSlot?>(new LineupSlot?[formation.SlotsFor(line)]));
        var waiting = new List<LineupPlayer>();

        // 1. Organizatörün koyduğu yer: hâlâ varsa ve boşsa tam orası.
        foreach (var player in players.OrderBy(p => p.Index))
        {
            if (player is { Line: { } line, Order: { } order } && order >= 0 && order < lines[line].Count && lines[line][order] is null)
            {
                lines[line][order] = new LineupSlot(line, player.Index, IsExternal: false);
            }
            else
            {
                waiting.Add(player);
            }
        }

        // 2. Diğerleri kendi hattının ilk boş yerine; hattı doluysa sonra en yakın hatta.
        var misfits = new List<LineupPlayer>();
        foreach (var player in waiting)
        {
            var wanted = player.Line ?? player.Position;
            if (!TryTake(lines, wanted, new LineupSlot(wanted, player.Index, IsExternal: false)))
            {
                misfits.Add(player);
            }
        }

        foreach (var player in misfits)
        {
            var line = Nearest(player.Line ?? player.Position, lines);
            Take(lines, line, new LineupSlot(line, player.Index, IsExternal: false));
        }

        for (var i = 0; i < externals; i++)
        {
            var line = ExternalFillOrder.FirstOrDefault(l => lines[l].Contains(null), Position.Midfielder);
            Take(lines, line, new LineupSlot(line, PlayerIndex: null, IsExternal: true));
        }

        return new TeamLineup(team, formation,
            [.. Lines.SelectMany(line => lines[line].Select(slot => slot ?? new LineupSlot(line, PlayerIndex: null, IsExternal: false)))]);
    }

    private static bool TryTake(Dictionary<Position, List<LineupSlot?>> lines, Position line, LineupSlot slot)
    {
        var free = lines[line].IndexOf(null);
        if (free < 0)
        {
            return false;
        }

        lines[line][free] = slot;
        return true;
    }

    /// <summary>Boş yer yoksa (saha büyüdüyse) hattın sonuna eklenir: kimse sahadan düşmez.</summary>
    private static void Take(Dictionary<Position, List<LineupSlot?>> lines, Position line, LineupSlot slot)
    {
        if (!TryTake(lines, line, slot))
        {
            lines[line].Add(slot);
        }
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

    /// <summary>Hattı dolu oyuncu için en yakın boş hat; eşit uzaklıkta geriye (kaleye doğru). Boş hat yoksa kendi hattı.</summary>
    private static Position Nearest(Position own, Dictionary<Position, List<LineupSlot?>> lines)
    {
        for (var distance = 1; distance < Lines.Length; distance++)
        {
            foreach (var line in new[] { own - distance, own + distance })
            {
                if (Enum.IsDefined(line) && lines[line].Contains(null))
                {
                    return line;
                }
            }
        }

        return own;
    }
}
