using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Entities;

/// <summary>
/// Dışarıdan gelen ("+1", Dilim 17): organizatörün getirdiği, platform üyesi olmayan kişi. Adı ve pozisyonu isteğe bağlı;
/// ad yalnızca kısa hâliyle saklanır ("Eren E.", KVKK: en az veri, kişi bize onay vermedi). Sahadaki yeri organizatörün
/// kararıysa saklanır (katılımdaki gibi takım + hat + sıra); değilse kural seçer. Maçtaki "dışarıdan gelen sayısı" bu
/// satırların sayısıdır, ayrıca saklanmaz.
/// </summary>
public class MatchGuest
{
    public Guid Id { get; private set; }

    public Guid MatchId { get; private set; }

    /// <summary>Maçtaki sırası (1'den): listede ve "+1" düğmelerinde aynı sıra kalsın diye. Silinenin numarası boş kalır.</summary>
    public int Ordinal { get; private set; }

    /// <summary>Kısa ad ("Eren E."); bilinmiyorsa <c>null</c>, kadroda "+1" görünür.</summary>
    public string? DisplayName { get; private set; }

    /// <summary>Organizatörün söylediği pozisyon; bilinmiyorsa <c>null</c>, kural boş bir yere koyar.</summary>
    public Position? Position { get; private set; }

    public Team? Team { get; private set; }

    public Position? Line { get; private set; }

    public int? SlotOrder { get; private set; }

    /// <summary>Where the +1 actually played (Dilim 22, N22-1); same as <see cref="MatchParticipation.PlayedTeam"/>.</summary>
    public Team? PlayedTeam { get; private set; }

    public Position? PlayedLine { get; private set; }

    public int? PlayedOrder { get; private set; }

    /// <summary>+1'in golü ve asisti (Dilim 30): organizatör yazar, ayrıca onay istemez. İkisi birlikte dolu ya da boş.</summary>
    public int? Goals { get; private set; }

    public int? Assists { get; private set; }

    public StatLine? Stats => Goals is { } g && Assists is { } a ? new StatLine(g, a) : null;

    private MatchGuest() { } // EF Core

    internal MatchGuest(Guid matchId, int ordinal, string? displayName, Position? position)
    {
        Id = Guid.NewGuid();
        MatchId = matchId;
        Ordinal = ordinal;
        (DisplayName, Position) = (displayName, position);
    }

    internal void Describe(string? displayName, Position? position) => (DisplayName, Position) = (displayName, position);

    internal void RecordStats(StatLine line) => (Goals, Assists) = (line.Goals, line.Assists);

    internal void Place(Team team, Position line, int order) => (Team, Line, SlotOrder) = (team, line, order);

    internal void ClearPlace() => (Team, Line, SlotOrder) = (null, null, null);

    internal void RecordPlayed(Team team, Position line, int order) => (PlayedTeam, PlayedLine, PlayedOrder) = (team, line, order);
}
