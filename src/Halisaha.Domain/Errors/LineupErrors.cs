using Halisaha.Domain.Common;

namespace Halisaha.Domain.Errors;

/// <summary>Kadro düzeninin hataları (Dilim 16). Hepsi organizatörün gönderdiği düzenle ilgili; sıra <c>Match.ArrangeLineup</c>'ta.</summary>
public static class LineupErrors
{
    public static DomainException OpponentHalf() =>
        DomainException.Validation("lineup.opponent_half", "The top half belongs to the opponent; only team A can be arranged.");

    public static DomainException FormationRequired() =>
        DomainException.Validation("lineup.formation_required", "Every team on the pitch needs a formation.");

    public static DomainException InvalidFormation() =>
        DomainException.Validation("lineup.invalid_formation", "The formation is not in the catalog for this team size.");

    public static DomainException DuplicatePlayer() =>
        DomainException.Validation("lineup.duplicate_player", "A player can be placed only once.");

    public static DomainException InvalidSlot() =>
        DomainException.Validation("lineup.invalid_slot", "The slot does not exist in this formation.");

    public static DomainException SlotTaken() =>
        DomainException.Validation("lineup.slot_taken", "Two players were placed on the same slot.");

    public static DomainException TeamFull() =>
        DomainException.Validation("lineup.team_full", "A team cannot have more players than the team size.");

    /// <summary>Takım dengeleme yalnızca karma maçta (Dilim 18; iş kuralı): rakipli maçta bizim tek takımımız var.</summary>
    public static DomainException BalanceMixedOnly() =>
        DomainException.Conflict("lineup.balance_mixed_only", "Teams can be balanced only in a mixed match.");

    /// <summary>Dengelenecek en az iki üye yok (Dilim 18): yalnızca organizatör kadrodayken bölünecek bir şey yok.</summary>
    public static DomainException BalanceTooFew() =>
        DomainException.Conflict("lineup.balance_too_few", "At least two members are needed to balance the teams.");

    /// <summary>Düzende kadroda olmayan biri var: düzen hazırlanırken biri ayrıldı ya da çıkarıldı. İstemci yeniden okur.</summary>
    public static DomainException RosterChanged() =>
        DomainException.Conflict("lineup.roster_changed", "The roster changed while the lineup was being edited.");
}
