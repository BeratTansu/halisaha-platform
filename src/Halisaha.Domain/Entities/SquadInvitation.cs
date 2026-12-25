using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Domain.Entities;

/// <summary>
/// Kişisel takım daveti (Karar 42-3). Kabul edilen ve geri çekilen davetin satırı silinir (üyelik kendisi kayıttır); süresi dolan
/// <c>Pending</c> kalır, "doldu" hesaplanır. Reddedilen, yeniden davet beklemesi için kalır.
/// </summary>
public class SquadInvitation
{
    /// <summary>Cevapsız davet bu süre sonra düşer; redden sonra aynı kişiye bu kadar yeni davet gitmez.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    public Guid Id { get; private set; }
    public Guid SquadId { get; private set; }
    public Guid PlayerId { get; private set; }
    public Guid InvitedById { get; private set; }
    public SquadInvitationStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? RespondedAt { get; private set; }

    private SquadInvitation() { } // EF Core

    private SquadInvitation(Guid squadId, Guid playerId, Guid invitedById, DateTimeOffset now) =>
        (Id, SquadId, PlayerId, InvitedById, Status, CreatedAt) =
        (Guid.NewGuid(), squadId, playerId, invitedById, SquadInvitationStatus.Pending, now);

    public bool IsOpenAt(DateTimeOffset now) => Status == SquadInvitationStatus.Pending && now < CreatedAt + Lifetime;

    /// <param name="before">Bu takımdan bu oyuncuya eski davet satırları; süresi geçmiş olanları handler siler.</param>
    /// <param name="blocked">Yöneticilerden biriyle oyuncu arasında engel var.</param>
    public static SquadInvitation Send(
        Squad squad, Guid actorId, Guid playerId, IReadOnlyCollection<SquadInvitation> before, bool blocked, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(before);
        squad.EnsureManager(actorId);
        if (squad.MemberOf(playerId) is not null)
        {
            throw SquadErrors.AlreadyMember();
        }

        if (before.Any(i => i.IsOpenAt(now)))
        {
            throw SquadErrors.InvitationPending();
        }

        // Engel ve "az önce reddetti" aynı cevap: hangisi olduğu söylenmez.
        if (blocked || before.Any(i => i.RespondedAt is { } at && now < at + Lifetime))
        {
            throw SquadErrors.InvitationUnavailable();
        }

        if (squad.IsFull)
        {
            throw SquadErrors.Full();
        }

        squad.Tell(NotificationType.SquadInvitationReceived, playerId, actorId, now);
        return new SquadInvitation(squad.Id, playerId, actorId, now);
    }

    /// <summary>Davetli kabul eder; handler satırı siler.</summary>
    public void Accept(Squad squad, Guid actorId, int memberships, bool blocked, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(squad);
        EnsureOpenFor(actorId, now);
        if (squad.IsClosed || squad.Id != SquadId || blocked)
        {
            throw SquadErrors.InvitationNotFound();
        }

        // Davet beklerken bağlantıyla girmiş olabilir: davet kapanır, ikinci üyelik doğmaz.
        if (squad.MemberOf(actorId) is not null)
        {
            return;
        }

        squad.AddInvited(actorId, memberships, now);
        // Davet eden artık üye olmayabilir; o zaman kaptan öğrenir.
        squad.Tell(NotificationType.SquadInvitationAccepted, squad.MemberOf(InvitedById) is null ? squad.CaptainId : InvitedById, actorId, now);
    }

    public void Reject(Guid actorId, DateTimeOffset now)
    {
        EnsureOpenFor(actorId, now);
        (Status, RespondedAt) = (SquadInvitationStatus.Rejected, now);
    }

    // Başkasının daveti "yok"tur.
    private void EnsureOpenFor(Guid actorId, DateTimeOffset now)
    {
        if (PlayerId != actorId || !IsOpenAt(now))
        {
            throw SquadErrors.InvitationNotFound();
        }
    }
}
