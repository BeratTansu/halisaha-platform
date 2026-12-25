using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Domain.Entities;

/// <summary>Başvurudan önce bilinmesi gerekenler; handler kilitler altında okur.</summary>
/// <param name="Memberships">Oyuncunun bugünkü takım sayısı.</param>
/// <param name="Pending">Oyuncunun başka takımlarda cevap bekleyen başvuruları.</param>
/// <param name="PlayedRecently">Bu takımın son <see cref="SquadApplication.AfterMatch"/> içindeki bir maçında oynadı ve "geldi" işaretlendi.</param>
/// <param name="Blocked">Yöneticilerden biriyle arasında engel var.</param>
public sealed record ApplicantFacts(int Memberships, int Pending, bool PlayedRecently, bool Blocked);

/// <summary>
/// Takıma başvuru (Karar 42, Paket 3). Kabul edilen ve geri çekilen başvurunun satırı silinir (üyelik kendisi kayıttır); süresi dolan
/// <c>Pending</c> kalır, "doldu" hesaplanır. Reddedilen, yeniden başvuru beklemesi için kalır. Davetin (<see cref="SquadInvitation"/>) tersi.
/// </summary>
public class SquadApplication
{
    public const int MaxPendingPerPlayer = 5;

    /// <summary>Cevapsız başvuru bu süre sonra düşer.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    /// <summary>Redden sonra aynı takıma bu kadar yeniden başvurulmaz.</summary>
    public static readonly TimeSpan WaitAfterRejection = TimeSpan.FromDays(30);

    /// <summary>Dışarıdan oynayan, maçtan sonra bu süre ilan kapalıyken de başvurabilir ve takım onu davet edebilir.</summary>
    public static readonly TimeSpan AfterMatch = TimeSpan.FromDays(14);

    public Guid Id { get; private set; }
    public Guid SquadId { get; private set; }
    public Guid PlayerId { get; private set; }
    public SquadApplicationStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? RespondedAt { get; private set; }

    private SquadApplication() { } // EF Core

    public bool IsOpenAt(DateTimeOffset now) => Status == SquadApplicationStatus.Pending && now < CreatedAt + Lifetime;

    /// <param name="before">Bu oyuncunun bu takıma eski başvuruları; bitmiş olanları handler siler.</param>
    public static SquadApplication Send(
        Squad squad, Guid playerId, IReadOnlyCollection<SquadApplication> before, ApplicantFacts facts, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(facts);
        if (squad.IsClosed)
        {
            throw SquadErrors.NotFound();
        }

        if (squad.MemberOf(playerId) is not null)
        {
            throw SquadErrors.AlreadyMember();
        }

        if (before.Any(a => a.IsOpenAt(now)))
        {
            throw SquadErrors.ApplicationPending();
        }

        if (!facts.PlayedRecently && !squad.SeeksPlayersAt(now))
        {
            throw SquadErrors.NotSeekingPlayers();
        }

        // Engel, "az önce reddedildi" ve "çıkarılmıştı" aynı cevap: hangisi olduğu söylenmez.
        if (facts.Blocked || squad.Removals.Any(r => r.UserId == playerId)
            || before.Any(a => a.RespondedAt is { } at && now < at + WaitAfterRejection))
        {
            throw SquadErrors.ApplicationUnavailable();
        }

        if (squad.IsFull)
        {
            throw SquadErrors.Full();
        }

        Squad.EnsureCanJoinAnother(facts.Memberships);
        if (facts.Pending >= MaxPendingPerPlayer)
        {
            throw SquadErrors.TooManyApplications();
        }

        foreach (var manager in squad.Managers)
        {
            squad.Tell(NotificationType.SquadApplicationReceived, manager, playerId, now);
        }

        return new SquadApplication { Id = Guid.NewGuid(), SquadId = squad.Id, PlayerId = playerId, Status = SquadApplicationStatus.Pending, CreatedAt = now };
    }

    /// <summary>Yönetici takıma alır; handler satırı siler.</summary>
    /// <param name="memberships">Oyuncunun bugünkü takım sayısı.</param>
    public void Accept(Squad squad, Guid actorId, int memberships, bool blocked, DateTimeOffset now)
    {
        EnsureAnswerable(squad, actorId, now);
        if (blocked)
        {
            throw SquadErrors.ApplicationNotFound();
        }

        // Başvuru beklerken bağlantıyla girmiş olabilir: ikinci üyelik doğmaz.
        if (squad.MemberOf(PlayerId) is not null)
        {
            return;
        }

        squad.AddInvited(PlayerId, memberships, now);
        squad.Tell(NotificationType.SquadApplicationAccepted, PlayerId, actorId, now);
    }

    /// <summary>Nedensiz ret; kimin reddettiği söylenmez.</summary>
    public void Reject(Squad squad, Guid actorId, DateTimeOffset now)
    {
        EnsureAnswerable(squad, actorId, now);
        (Status, RespondedAt) = (SquadApplicationStatus.Rejected, now);
        squad.Tell(NotificationType.SquadApplicationRejected, PlayerId, actorUserId: null, now);
    }

    /// <summary>Başvuran vazgeçer; handler satırı siler, takıma haber gitmez.</summary>
    public void Withdraw(Guid actorId, DateTimeOffset now)
    {
        if (PlayerId != actorId || !IsOpenAt(now))
        {
            throw SquadErrors.ApplicationNotFound();
        }
    }

    private void EnsureAnswerable(Squad squad, Guid actorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(squad);
        squad.EnsureManager(actorId);
        if (squad.Id != SquadId || !IsOpenAt(now))
        {
            throw SquadErrors.ApplicationNotFound();
        }
    }
}
