using Halisaha.Web.Api;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Matches;

/// <summary>Sahada bir yerin adresi: takım ve takımın yer listesindeki sırası (kaleden forvete).</summary>
public readonly record struct SlotRef(Team Team, int Index);

/// <summary>
/// Organizatörün ekranda düzenlediği, henüz kaydedilmemiş saha (Dilim 16, karar V3: taslak + tek "Kaydet"). Sunucunun
/// sahasından başlar; yalnızca yerleri değiştirir: dokun-dokun ya da sürükle aynı <see cref="Move"/>'u çağırır. Kural burada
/// değil: kaydedince sunucu doğrular ve sahayı yeniden kurar (düzende olmayanları o yerleştirir). Dilim 17: +1'ler de
/// oyuncu gibi seçilir ve taşınır ("+1" kararı A).
/// </summary>
public sealed class LineupDraft
{
    private static readonly Position[] Lines = [Position.Goalkeeper, Position.Defender, Position.Midfielder, Position.Forward];

    private readonly Dictionary<Team, (string Formation, List<LineupSlot> Slots)> teams;

    private LineupDraft(Lineup lineup, bool dirty)
    {
        Dirty = dirty;
        HasOpponent = lineup.HasOpponent;
        Formations = lineup.Formations ?? [];
        teams = lineup.Teams.ToDictionary(t => t.Team, t => (t.Formation, t.Slots.ToList()));
    }

    /// <param name="dirty">
    /// Dilim 18: dengeleme önerisinden kurulan taslak baştan "değişmiş"tir: sunucudaki düzenden farklıdır, "Uygula" kaydeder.
    /// </param>
    public static LineupDraft From(Lineup lineup, bool dirty = false)
    {
        ArgumentNullException.ThrowIfNull(lineup);
        return new LineupDraft(lineup, dirty);
    }

    public bool HasOpponent { get; }

    public IReadOnlyList<string> Formations { get; }

    /// <summary>Seçili oyuncu: bir sonraki dokunuş onu oraya taşır.</summary>
    public SlotRef? Selected { get; private set; }

    /// <summary>Sunucudaki hâlinden farklı mı ("Kaydet" yalnızca o zaman açık).</summary>
    public bool Dirty { get; private set; }

    public IEnumerable<Team> Teams => teams.Keys.OrderBy(t => t);

    public string FormationOf(Team team) => teams[team].Formation;

    public LineupSlot SlotAt(SlotRef slot) => teams[slot.Team].Slots[slot.Index];

    /// <summary>Çizmek için: aynı şekilde, sunucunun sahası gibi.</summary>
    public Lineup ToLineup() => new(HasOpponent, [.. Teams.Select(t => new TeamLineup(t, teams[t].Formation, teams[t].Slots))]);

    /// <summary>
    /// Dokunuş. Seçili yoksa ve yerde oyuncu varsa onu seçer; aynı yere ikinci dokunuş seçimi bırakır; başka yere dokunuş
    /// seçileni oraya taşır (boşsa geçer, doluysa yer değiştirirler). Boş yer seçilmez.
    /// </summary>
    public void Tap(SlotRef slot)
    {
        if (Selected is not { } selected)
        {
            Selected = IsOccupied(SlotAt(slot)) ? slot : null;
            return;
        }

        Selected = null;
        if (selected != slot)
        {
            Move(selected, slot);
        }
    }

    /// <summary>Oyuncuyu ya da +1'i bir yere taşır; oradaki (oyuncu, +1 ya da boş) onun eski yerine geçer.</summary>
    public void Move(SlotRef from, SlotRef to)
    {
        if (from == to || !IsOccupied(SlotAt(from)))
        {
            return;
        }

        var (a, b) = (SlotAt(from), SlotAt(to));
        teams[from.Team].Slots[from.Index] = b with { Line = a.Line };
        teams[to.Team].Slots[to.Index] = a with { Line = b.Line };
        (Selected, Dirty) = (null, true);
    }

    public void ClearSelection() => Selected = null;

    /// <summary>Yerde biri var mı: kadro oyuncusu ya da +1.</summary>
    public static bool IsOccupied(LineupSlot slot) => slot.Player is not null || slot.External;

    /// <summary>
    /// Takımın dizilişini değiştirir: yerler yeniden kurulur; herkes önce kendi hattına (soldan), sığmayan en yakın hattın boş
    /// yerine (eşitse geriye). Yalnızca ekrandaki taslak; kaydedince son sözü sunucu söyler.
    /// </summary>
    public void SetFormation(Team team, string formation)
    {
        if (teams[team].Formation == formation || Parse(formation) is not { } counts)
        {
            return;
        }

        var old = teams[team].Slots;
        var rebuilt = Lines.SelectMany(line => Enumerable.Repeat(new LineupSlot(line, null, false), counts[line])).ToList();
        var occupants = old.Where(s => s.Player is not null || s.External).ToList();
        var waiting = new List<LineupSlot>();

        foreach (var occupant in occupants)
        {
            var free = rebuilt.FindIndex(s => s.Line == occupant.Line && s.Player is null && !s.External);
            if (free >= 0)
            {
                rebuilt[free] = occupant;
            }
            else
            {
                waiting.Add(occupant);
            }
        }

        foreach (var occupant in waiting)
        {
            var free = rebuilt
                .Select((s, i) => (s, i))
                .Where(x => x.s.Player is null && !x.s.External)
                .OrderBy(x => Math.Abs(x.s.Line - occupant.Line))
                .ThenBy(x => x.s.Line)
                .Select(x => (int?)x.i)
                .FirstOrDefault();
            if (free is { } index)
            {
                rebuilt[index] = occupant with { Line = rebuilt[index].Line };
            }
            else
            {
                rebuilt.Add(occupant); // sığmadı (saha küçüldüyse): kaybolmasın, sunucu yerini düzeltir
            }
        }

        teams[team] = (formation, rebuilt);
        (Selected, Dirty) = (null, true);
    }

    /// <summary>Kaydedilecek düzen: sahadaki her oyuncunun takımı, hattı ve hattaki sırası.</summary>
    public IReadOnlyList<LineupPlacement> Placements(IReadOnlyList<RosterPlayer> players)
    {
        ArgumentNullException.ThrowIfNull(players);
        var placements = new List<LineupPlacement>();
        foreach (var team in Teams)
        {
            foreach (var line in Lines)
            {
                var order = 0;
                foreach (var slot in teams[team].Slots.Where(s => s.Line == line))
                {
                    if (slot.Player is { } index && index < players.Count && players[index].PlayerId is { } id)
                    {
                        placements.Add(new LineupPlacement(id, team, line, order));
                    }

                    order++;
                }
            }
        }

        return placements;
    }

    /// <summary>Dilim 17: sahadaki her +1'in yeri. Id'si bilinmeyen (eski cevap) +1 gönderilmez; yerini sunucu seçer.</summary>
    public IReadOnlyList<GuestPlacement> GuestPlacements(IReadOnlyList<RosterGuest> guests)
    {
        ArgumentNullException.ThrowIfNull(guests);
        var placements = new List<GuestPlacement>();
        foreach (var team in Teams)
        {
            foreach (var line in Lines)
            {
                var order = 0;
                foreach (var slot in teams[team].Slots.Where(s => s.Line == line))
                {
                    if (slot.Guest is { } index && index < guests.Count && guests[index].Id != Guid.Empty)
                    {
                        placements.Add(new GuestPlacement(guests[index].Id, team, line, order));
                    }

                    order++;
                }
            }
        }

        return placements;
    }

    private static Dictionary<Position, int>? Parse(string formation)
    {
        var parts = formation.Split('-');
        if (parts.Length != 3 || !parts.All(p => int.TryParse(p, out _)))
        {
            return null;
        }

        return new Dictionary<Position, int>
        {
            [Position.Goalkeeper] = 1,
            [Position.Defender] = int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture),
            [Position.Midfielder] = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture),
            [Position.Forward] = int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture),
        };
    }
}

/// <summary>"Kaydet"in gönderdiği: iki takımın dizilişi (rakipli maçta B yok), oyuncuların ve +1'lerin yerleri.</summary>
public sealed record LineupSave(
    string FormationA, string? FormationB, IReadOnlyList<LineupPlacement> Placements, IReadOnlyList<GuestPlacement>? GuestPlacements = null);
