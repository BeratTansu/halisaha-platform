using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>Davet hataları (Dilim 10). Davet sınırı domain'de: <c>RequestErrors.InvitationLimitReached</c>.</summary>
public static class InvitationErrors
{
    /// <summary>
    /// Id ile davet yalnızca birlikte oynadıklarına ve (Dilim 26) arkadaşlarına (403): tanımadığın birini kodu olmadan davet edemezsin. Olmayan Id de
    /// bunu alır; "bu kişi var mı" sızmaz.
    /// </summary>
    /// <summary>
    /// Dilim 26 (A7, B4): organizatörle oyuncu arasında engel var (iki yönden biri). Hangisinin engellediği söylenmez; "davet
    /// edilemiyor" kadar.
    /// </summary>
    public static DomainException Unavailable() =>
        DomainException.Conflict("invitation.unavailable", "This player cannot be invited.");

    /// <summary>
    /// Dilim 27 (D7): bu organizatör bu müsait oyuncuya son 24 saatte bir havuz daveti gönderdi. Arkadaşa ve birlikte oynanana
    /// uygulanmaz.
    /// </summary>
    public static DomainException PoolLimit() =>
        DomainException.Conflict("invitation.pool_limit", "You already invited this available player from the pool in the last 24 hours.");

    public static DomainException NotTeammate() =>
        DomainException.Forbidden("invitation.not_teammate", "You can invite players you have played with, or anyone by their player code.");
}
