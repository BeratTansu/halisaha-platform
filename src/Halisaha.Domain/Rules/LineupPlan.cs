using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>Organizatörün bir oyuncu için seçtiği yer (Dilim 16): takım, hat ve hattaki sıra (soldan, 0'dan).</summary>
public sealed record LineupPlacement(Guid PlayerId, Team Team, Position Line, int Order);

/// <summary>
/// Organizatörün kaydettiği düzen, bütün hâliyle (karar V3: taslak + tek "Kaydet"). Düzende olmayan kadro oyuncusunun yerini
/// kural seçer (karar V4). Rakipli maçta yalnızca A'nın dizilişi ve yerleri.
/// </summary>
public sealed record LineupPlan(
    Formation? FormationA, Formation? FormationB, IReadOnlyList<LineupPlacement> Placements,
    IReadOnlyList<GuestPlacement>? GuestPlacements = null)
{
    /// <summary>Dilim 17: +1'lerin yerleri; düzende olmayan +1'in yerini kural seçer.</summary>
    public IReadOnlyList<GuestPlacement> Guests => GuestPlacements ?? [];
}

/// <summary>Organizatörün bir +1 için seçtiği yer (Dilim 17, "+1" kararı A): oyuncununki gibi takım, hat, sıra.</summary>
public sealed record GuestPlacement(Guid GuestId, Team Team, Position Line, int Order);
