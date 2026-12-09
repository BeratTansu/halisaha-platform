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
/// Yerleştirilecek +1 (Dilim 17): kadrodaki +1 listesindeki sırası, organizatörün söylediği pozisyon (yoksa <c>null</c>) ve
/// organizatörün koyduğu yer (takım, hat, sıra; yoksa kural seçer).
/// </summary>
public sealed record LineupGuest(int Index, Position? Position, Team? Team = null, Position? Line = null, int? Order = null);

/// <summary>
/// Sahada bir yer. <paramref name="PlayerIndex"/> kadro listesindeki oyuncu; <paramref name="IsExternal"/> dışarıdan gelen,
/// <paramref name="GuestIndex"/> onun +1 listesindeki sırası (Dilim 17); ikisi de yoksa boş yer.
/// </summary>
public sealed record LineupSlot(Position Line, int? PlayerIndex, bool IsExternal, int? GuestIndex = null)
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

    /// <summary>Adsız, pozisyonsuz +1'ler (Dilim 15–16'nın sözleşmesi): yalnızca sayı.</summary>
    public static Lineup Arrange(
        MatchType type, int capacity, int externalPlayerCount, IReadOnlyList<LineupPlayer> players,
        Formation? formationA = null, Formation? formationB = null) =>
        Arrange(type, capacity, [.. Enumerable.Range(0, externalPlayerCount).Select(i => new LineupGuest(i, null))], players, formationA, formationB);

    /// <summary>
    /// Dilim 17: +1'ler pozisyonu ve organizatörün koyduğu yerle. Pozisyonu bilinen +1 oyuncu gibi takımına ve hattına
    /// yerleşir (organizatörün söylediği, sonradan başvuranın tercihinden önce gelir); pozisyonu bilinmeyen kalan yerlere.
    /// </summary>
    public static Lineup Arrange(
        MatchType type, int capacity, IReadOnlyList<LineupGuest> guests, IReadOnlyList<LineupPlayer> players,
        Formation? formationA = null, Formation? formationB = null)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(guests);

        var teamSize = MatchSizes.TeamSizeOf(type, capacity);
        var isManual = formationA is not null || formationB is not null
            || players.Any(p => p.Team is not null || p.Line is not null)
            || guests.Any(g => g.Team is not null || g.Line is not null);

        // Kadro oyuncuları ve pozisyonu ya da yeri bilinen +1'ler aynı kurala girer; kalan +1'ler en sonda boş yerlere.
        var occupants = players.Select(p => new Occupant(p.Index, Guest: false, p.Position, p.Team, p.Line, p.Order))
            .Concat(guests.Where(g => g.Position is not null || g.Team is not null)
                .Select(g => new Occupant(g.Index, Guest: true, g.Position, g.Team, g.Line, g.Order)))
            .ToList();
        var anonymous = guests.Where(g => g.Position is null && g.Team is null).Select(g => g.Index).ToList();

        if (type == MatchType.WithOpponent)
        {
            // Rakipli maçta herkes bizim takımda; atanmış takım anlamsız.
            return new Lineup([Place(Team.A, teamSize, occupants, anonymous, formationA)], HasOpponent: true, isManual, Formations.For(teamSize));
        }

        var (teamA, teamB) = SplitIntoTeams(teamSize, occupants);

        // Kalan +1'ler daha çok boş yeri olan takıma (eşitse A).
        var anonymousA = new List<int>();
        var anonymousB = new List<int>();
        foreach (var index in anonymous)
        {
            if (teamSize - teamA.Count - anonymousA.Count >= teamSize - teamB.Count - anonymousB.Count)
            {
                anonymousA.Add(index);
            }
            else
            {
                anonymousB.Add(index);
            }
        }

        return new Lineup(
            [Place(Team.A, teamSize, teamA, anonymousA, formationA), Place(Team.B, teamSize, teamB, anonymousB, formationB)],
            HasOpponent: false, isManual, Formations.For(teamSize));
    }

    /// <summary>Sahaya girecek biri: kadro oyuncusu ya da +1 (<paramref name="Guest"/>). Pozisyonu yalnızca +1'de boş olabilir.</summary>
    private sealed record Occupant(int Index, bool Guest, Position? Position, Team? Team, Position? Line, int? Order)
    {
        public LineupSlot SlotAt(Position line) =>
            Guest ? new LineupSlot(line, PlayerIndex: null, IsExternal: true, GuestIndex: Index) : new LineupSlot(line, Index, IsExternal: false);
    }

    private static (List<Occupant> A, List<Occupant> B) SplitIntoTeams(int teamSize, IReadOnlyList<Occupant> occupants)
    {
        var a = occupants.Where(p => p.Team == Team.A).ToList();
        var b = occupants.Where(p => p.Team == Team.B).ToList();

        foreach (var occupant in occupants.Where(p => p.Team is null).OrderBy(p => p.Position).ThenBy(p => p.Guest).ThenBy(p => p.Index))
        {
            var target = Choose(a, b, occupant.Position!.Value, teamSize);
            target.Add(occupant);
        }

        return (a, b);
    }

    private static List<Occupant> Choose(List<Occupant> a, List<Occupant> b, Position position, int teamSize)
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

    private static TeamLineup Place(Team team, int teamSize, IReadOnlyList<Occupant> occupants, IReadOnlyList<int> anonymous, Formation? chosen)
    {
        // Kadro kapasiteyi aşamaz; yine de aşarsa saha büyür, kimse kaybolmaz.
        var size = Math.Max(teamSize, occupants.Count + anonymous.Count);
        var formation = chosen is not null && Formations.Fits(chosen, size) ? chosen : Best(Formations.For(size), occupants);

        // Her hat soldan sağa yerler; null = boş.
        var lines = Lines.ToDictionary(line => line, line => new List<LineupSlot?>(new LineupSlot?[formation.SlotsFor(line)]));
        var waiting = new List<Occupant>();

        // 1. Organizatörün koyduğu yer: hâlâ varsa ve boşsa tam orası. Önce oyuncular, sonra +1'ler.
        foreach (var occupant in occupants.OrderBy(p => p.Guest).ThenBy(p => p.Index))
        {
            if (occupant is { Line: { } line, Order: { } order } && order >= 0 && order < lines[line].Count && lines[line][order] is null)
            {
                lines[line][order] = occupant.SlotAt(line);
            }
            else
            {
                waiting.Add(occupant);
            }
        }

        // 2. Diğerleri kendi hattının ilk boş yerine; hattı doluysa sonra en yakın hatta. Pozisyonunu organizatörün söylediği
        //    +1'ler önce: maçı açarken getirdiği kaleci, sonradan başvuran kalecinin tercihinden önce gelir (Dilim 17, G4).
        var misfits = new List<Occupant>();
        var positionless = new List<Occupant>();
        foreach (var occupant in waiting.OrderByDescending(p => p.Guest).ThenBy(p => p.Index))
        {
            // Dilim 18: takımı verilmiş ama pozisyonu bilinmeyen +1 (dengeleme önerisi): takımında, pozisyonsuz +1'lerin sırasıyla.
            if ((occupant.Line ?? occupant.Position) is not { } wanted)
            {
                positionless.Add(occupant);
            }
            else if (!TryTake(lines, wanted, occupant.SlotAt(wanted)))
            {
                misfits.Add(occupant);
            }
        }

        foreach (var occupant in misfits)
        {
            var line = Nearest(occupant.Line ?? occupant.Position!.Value, lines);
            Take(lines, line, occupant.SlotAt(line));
        }

        foreach (var occupant in positionless)
        {
            var line = ExternalFillOrder.FirstOrDefault(l => lines[l].Contains(null), Position.Midfielder);
            Take(lines, line, occupant.SlotAt(line));
        }

        // 3. Pozisyonu bilinmeyen +1'ler kalan yerlere: orta saha, defans, forvet, kale (kale boş kalırsa "kaleci lazım" görünsün).
        foreach (var index in anonymous)
        {
            var line = ExternalFillOrder.FirstOrDefault(l => lines[l].Contains(null), Position.Midfielder);
            Take(lines, line, new LineupSlot(line, PlayerIndex: null, IsExternal: true, GuestIndex: index));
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

    private static Formation Best(IReadOnlyList<Formation> candidates, IReadOnlyList<Occupant> players)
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
