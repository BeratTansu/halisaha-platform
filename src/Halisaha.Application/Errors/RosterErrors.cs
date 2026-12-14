using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>Kadro kartı hataları (Dilim 26 Parti 2).</summary>
public static class RosterErrors
{
    /// <summary>
    /// Bu maçta böyle bir katılım yok ya da sen bu maçın kadrosunda değilsin (404; ikisi ayırt edilmez: katılımın kime ait olduğu sızmaz).
    /// </summary>
    public static DomainException ParticipantNotFound() =>
        DomainException.NotFound("participant.not_found", "No such player was found on this match's roster.");
}
