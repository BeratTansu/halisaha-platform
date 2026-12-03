using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>Davet hataları (Dilim 10). Davet sınırı domain'de: <c>RequestErrors.InvitationLimitReached</c>.</summary>
public static class InvitationErrors
{
    /// <summary>
    /// Id ile davet yalnızca birlikte oynadıklarına (403): tanımadığın birini kodu olmadan davet edemezsin. Olmayan Id de
    /// bunu alır; "bu kişi var mı" sızmaz.
    /// </summary>
    public static DomainException NotTeammate() =>
        DomainException.Forbidden("invitation.not_teammate", "You can invite players you have played with, or anyone by their player code.");
}
