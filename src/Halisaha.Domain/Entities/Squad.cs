using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Domain.Entities;

/// <summary>
/// Kalıcı takım (Karar 42). Koddaki adı Squad: <see cref="Team"/> maçın iki yarısıdır (A, B). Üyeler ve rolleri takımın içindedir; kim
/// ne yapabilir sorusunun cevabı yalnızca burada. Her takımda tam bir kaptan vardır, kapanmış takım hiçbir komut kabul etmez.
/// Hata sırası: Şekil (400) → Kim (404 üye değil, 403 yetkisi yok) → Ne (409).
/// </summary>
public class Squad : INotificationSource
{
    public const int MinNameLength = 3;
    public const int MaxNameLength = 24;
    public const int MaxMembers = 18;
    public const int MaxDeputies = 2;

    /// <summary>Bir kişinin üye ve kaptan olabileceği takım sayısı: sahte takım yığılmasın.</summary>
    public const int MaxMemberships = 10;
    public const int MaxCaptaincies = 3;

    /// <summary>"Topçu arıyoruz" ilanı bu kadar açık kalır (Karar 42, Paket 3).</summary>
    public static readonly TimeSpan PlayerAdLifetime = TimeSpan.FromDays(30);

    private readonly List<SquadMember> _members = [];
    private readonly List<SquadRemoval> _removals = [];
    private readonly List<Notification> _notifications = [];

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int DistrictId { get; private set; }
    public JerseyColor Color { get; private set; }

    /// <summary>Takımın genel havası; yeni maça hazır gelir. Boş: yazılmadı.</summary>
    public Tempo? Tempo { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Kapandıysa anı. Satır kalır: oynanmış maçlarda takımın adı görünür.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    public IReadOnlyCollection<SquadMember> Members => _members;

    /// <summary>Çıkarılanlar: davet bağlantısıyla geri giremez, yalnızca kişisel davetle.</summary>
    public IReadOnlyCollection<SquadRemoval> Removals => _removals;

    /// <summary>"Bize maç teklif et" bağlantısının kodu (Karar 42, Paket 2); boşsa bağlantı kapalı. Yenilenince eskisi çalışmaz.</summary>
    public Guid? OfferCode { get; private set; }

    /// <summary>"Topçu arıyoruz" ilanı: aranan mevkiler ve son günü. Kapalıysa ikisi de boş; bütün takımlar kapalı başlar.</summary>
    public PositionSet? WantedPositions { get; private set; }

    public DateTimeOffset? WantedUntil { get; private set; }

    public bool IsClosed => ClosedAt is not null;
    public bool IsFull => _members.Count >= MaxMembers;
    public Guid CaptainId => _members.Single(m => m.Role == SquadRole.Captain).UserId;

    private Squad() { } // EF Core

    /// <param name="memberships">Kurucunun bugün üyesi olduğu takım sayısı.</param>
    /// <param name="captaincies">Bunlardan kaptanı oldukları.</param>
    public static Squad Create(
        Guid captainId, string? name, int districtId, JerseyColor color, Tempo? tempo, int memberships, int captaincies, DateTimeOffset now)
    {
        if (captainId == Guid.Empty)
        {
            throw new ArgumentException("Captain is required.", nameof(captainId));
        }

        var squad = new Squad { Id = Guid.NewGuid(), CreatedAt = now };
        squad.Describe(name, districtId, color, tempo);
        EnsureCanJoinAnother(memberships);
        EnsureCanLeadAnother(captaincies);
        squad._members.Add(new SquadMember(squad.Id, captainId, SquadRole.Captain, now));
        return squad;
    }

    public SquadMember? MemberOf(Guid userId) => _members.FirstOrDefault(m => m.UserId == userId);

    public bool IsManager(Guid userId) => MemberOf(userId)?.IsManager == true;

    /// <summary>Kaptan, sonra yardımcılar (en eskisi önce).</summary>
    public IReadOnlyList<Guid> Managers =>
        [.. _members.Where(m => m.IsManager).OrderBy(m => m.Role).ThenBy(m => m.JoinedAt).ThenBy(m => m.UserId).Select(m => m.UserId)];

    /// <summary>Üye olmayan için takım yoktur (404): başkasının takımı sızmaz. Kapanmış takım da öyle.</summary>
    public SquadMember EnsureMember(Guid actorId) =>
        IsClosed ? throw SquadErrors.NotFound() : MemberOf(actorId) ?? throw SquadErrors.NotFound();

    public void EnsureManager(Guid actorId)
    {
        if (!EnsureMember(actorId).IsManager)
        {
            throw SquadErrors.NotManager();
        }
    }

    public void EnsureCaptain(Guid actorId)
    {
        if (EnsureMember(actorId).Role != SquadRole.Captain)
        {
            throw SquadErrors.NotCaptain();
        }
    }

    public void Edit(Guid actorId, string? name, int districtId, JerseyColor color, Tempo? tempo)
    {
        EnsureCaptain(actorId);
        Describe(name, districtId, color, tempo);
    }

    /// <summary>Teklif bağlantısını açar ya da yeniler; <paramref name="open"/> yanlışsa kapatır. Yöneticiler yapar.</summary>
    public Guid? RenewOfferCode(Guid actorId, bool open)
    {
        EnsureManager(actorId);
        return OfferCode = open ? Guid.NewGuid() : null;
    }

    public bool SeeksPlayersAt(DateTimeOffset now) => !IsClosed && now < WantedUntil;

    /// <summary>İlanı açar ya da yeniler: mevkiler değişir, süre baştan başlar.</summary>
    public void SeekPlayers(Guid actorId, PositionSet positions, DateTimeOffset now)
    {
        if (positions == PositionSet.None || (positions & ~PositionSet.Any) != 0)
        {
            throw DomainException.Validation("squad.invalid_positions", "Choose at least one position.");
        }

        EnsureManager(actorId);
        if (IsFull)
        {
            throw SquadErrors.Full();
        }

        (WantedPositions, WantedUntil) = (positions, now + PlayerAdLifetime);
    }

    /// <summary>İlanı kapatır; bekleyen başvurular durur, cevaplanabilir.</summary>
    public void StopSeekingPlayers(Guid actorId)
    {
        EnsureManager(actorId);
        (WantedPositions, WantedUntil) = (null, null);
    }

    /// <summary>Bağlantıyla katılır; kaptan ve yardımcılar haber alır. Zaten üyeyse <c>false</c> (bağlantıya ikinci dokunuş).</summary>
    /// <param name="blocked">Yöneticilerden biriyle arasında engel var: bağlantı geçersiz görünür, nedeni söylenmez.</param>
    public bool JoinByLink(SquadLink link, Guid playerId, int memberships, bool blocked, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (IsClosed || link.SquadId != Id || !link.IsActiveAt(now))
        {
            throw SquadErrors.LinkInvalid();
        }

        if (MemberOf(playerId) is not null)
        {
            return false;
        }

        if (blocked)
        {
            throw SquadErrors.LinkInvalid();
        }

        if (_removals.Any(r => r.UserId == playerId))
        {
            throw SquadErrors.RemovedBefore();
        }

        Add(playerId, memberships, now);
        link.CountJoin();
        foreach (var manager in Managers)
        {
            Tell(NotificationType.SquadMemberJoined, manager, playerId, now);
        }

        return true;
    }

    /// <summary>Üye kendisi ayrılır; kaptan haber alır. Kaptan önce devreder ya da takımı kapatır.</summary>
    public void Leave(Guid actorId, DateTimeOffset now)
    {
        var member = EnsureMember(actorId);
        if (member.Role == SquadRole.Captain)
        {
            throw SquadErrors.CaptainCannotLeave();
        }

        _members.Remove(member);
        Tell(NotificationType.SquadMemberLeft, CaptainId, actorId, now);
    }

    public void Remove(Guid actorId, Guid playerId, DateTimeOffset now)
    {
        EnsureCaptain(actorId);
        var member = MemberOf(playerId) ?? throw SquadErrors.MemberNotFound();
        if (member.Role == SquadRole.Captain)
        {
            throw SquadErrors.CaptainCannotLeave();
        }

        _members.Remove(member);
        _removals.Add(new SquadRemoval(Id, playerId, now));
        Tell(NotificationType.SquadMemberRemoved, playerId, actorId, now);
    }

    /// <summary>Kaptan bir üyeyi yardımcı yapar ya da yardımcılığını alır.</summary>
    public void SetDeputy(Guid actorId, Guid playerId, bool deputy, DateTimeOffset now)
    {
        EnsureCaptain(actorId);
        var member = MemberOf(playerId) ?? throw SquadErrors.MemberNotFound();
        if (member.Role == SquadRole.Captain)
        {
            throw SquadErrors.AlreadyCaptain();
        }

        if (!deputy)
        {
            member.Become(SquadRole.Player);
            return;
        }

        if (member.Role == SquadRole.Deputy)
        {
            return;
        }

        if (_members.Count(m => m.Role == SquadRole.Deputy) >= MaxDeputies)
        {
            throw SquadErrors.TooManyDeputies();
        }

        member.Become(SquadRole.Deputy);
        Tell(NotificationType.SquadDeputyChosen, playerId, actorId, now);
    }

    /// <summary>Kaptanlık devredilir; eski kaptan, yer varsa yardımcı olur.</summary>
    /// <param name="captaincies">Yeni kaptanın bugün kaptanı olduğu takım sayısı.</param>
    public void Transfer(Guid actorId, Guid playerId, int captaincies, DateTimeOffset now)
    {
        EnsureCaptain(actorId);
        var next = MemberOf(playerId) ?? throw SquadErrors.MemberNotFound();
        if (next.Role == SquadRole.Captain)
        {
            throw SquadErrors.AlreadyCaptain();
        }

        EnsureCanLeadAnother(captaincies);
        var old = MemberOf(actorId)!;
        next.Become(SquadRole.Captain);
        old.Become(_members.Count(m => m.Role == SquadRole.Deputy) < MaxDeputies ? SquadRole.Deputy : SquadRole.Player);
        Tell(NotificationType.SquadCaptaincyReceived, playerId, actorUserId: null, now);
    }

    /// <summary>Takımı kapatır. Yaklaşan maç varsa önce o iptal edilir: kimsenin akşamı sessizce boşa çıkmasın.</summary>
    public void Close(Guid actorId, bool hasUpcomingMatch, DateTimeOffset now)
    {
        EnsureCaptain(actorId);
        if (hasUpcomingMatch)
        {
            throw SquadErrors.HasUpcomingMatch();
        }

        foreach (var member in _members)
        {
            Tell(NotificationType.SquadClosed, member.UserId, actorId, now);
        }

        ClosedAt = now;
    }

    /// <summary>
    /// Hesap silindi ya da askıya alındı (42-8): kaptansa kaptanlık en eski yardımcıya, yoksa en eski üyeye geçer; başka etkin üye yoksa
    /// takım kapanır. Askıda üyelik kalır (askı kalkınca döner, kaptanlık dönmez), silinen hesabın üyeliği gider. Sınırlar sorulmaz:
    /// takım kaptansız kalamaz.
    /// </summary>
    /// <param name="active">Hesabı etkin üyeler (ayrılanın kendisi sayılmaz).</param>
    public void Depart(Guid userId, IReadOnlySet<Guid> active, bool keepMembership, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(active);
        _removals.RemoveAll(r => r.UserId == userId && !keepMembership);
        if (IsClosed || MemberOf(userId) is not { } leaver)
        {
            return;
        }

        var wasCaptain = leaver.Role == SquadRole.Captain;
        if (wasCaptain)
        {
            var next = _members
                .Where(m => m != leaver && active.Contains(m.UserId))
                .OrderBy(m => m.Role).ThenBy(m => m.JoinedAt).ThenBy(m => m.UserId)
                .FirstOrDefault();
            if (next is null)
            {
                ClosedAt = now;
                if (!keepMembership)
                {
                    _members.Remove(leaver);
                }

                return;
            }

            next.Become(SquadRole.Captain);
            Tell(NotificationType.SquadCaptaincyReceived, next.UserId, actorUserId: null, now);
        }

        leaver.Become(SquadRole.Player);
        if (!keepMembership)
        {
            _members.Remove(leaver);
            if (!wasCaptain)
            {
                Tell(NotificationType.SquadMemberLeft, CaptainId, userId, now);
            }
        }
    }

    /// <summary>Site yöneticisi uygunsuz adı sıfırlar; kaptan haber alır ve yeni ad yazabilir.</summary>
    public void ResetName(DateTimeOffset now)
    {
        if (IsClosed)
        {
            throw SquadErrors.NotFound();
        }

        Name = $"Takım {BitConverter.ToUInt16(Id.ToByteArray()):00000}";
        Tell(NotificationType.SquadNameReset, CaptainId, actorUserId: null, now);
    }

    public void CloseByAdmin(DateTimeOffset now)
    {
        if (IsClosed)
        {
            throw SquadErrors.NotFound();
        }

        foreach (var member in _members)
        {
            Tell(NotificationType.SquadClosedByAdmin, member.UserId, actorUserId: null, now);
        }

        ClosedAt = now;
    }

    public IReadOnlyList<Notification> TakeNotifications()
    {
        var taken = _notifications.ToList();
        _notifications.Clear();
        return taken;
    }

    /// <summary>Kabul edilen davet: çıkarılmış olsa da girer, yönetici onu yeniden istedi.</summary>
    internal void AddInvited(Guid playerId, int memberships, DateTimeOffset now)
    {
        Add(playerId, memberships, now);
        _removals.RemoveAll(r => r.UserId == playerId);
    }

    internal void Tell(NotificationType type, Guid recipientUserId, Guid? actorUserId, DateTimeOffset now)
    {
        if (recipientUserId != actorUserId)
        {
            _notifications.Add(new Notification(recipientUserId, type, matchId: null, actorUserId, now, Id));
        }
    }

    private void Add(Guid playerId, int memberships, DateTimeOffset now)
    {
        if (IsFull)
        {
            throw SquadErrors.Full();
        }

        EnsureCanJoinAnother(memberships);
        _members.Add(new SquadMember(Id, playerId, SquadRole.Player, now));
        if (IsFull)
        {
            (WantedPositions, WantedUntil) = (null, null); // dolunca ilan kapanır; sonra yer açılsa da kendiliğinden açılmaz
        }
    }

    private void Describe(string? name, int districtId, JerseyColor color, Tempo? tempo)
    {
        // Kontrol karakterleri ve art arda boşluk tek boşluğa: "Yurt   Spor" ile oynanamaz.
        var cleaned = string.Join(' ', new string([.. (name ?? "").Select(c => char.IsControl(c) ? ' ' : c)])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length is < MinNameLength or > MaxNameLength)
        {
            throw DomainException.Validation("squad.invalid_name", $"The team name must have {MinNameLength} to {MaxNameLength} characters.");
        }

        if (districtId <= 0)
        {
            throw DomainException.Validation("squad.district_required", "District is required.");
        }

        if (!Enum.IsDefined(color))
        {
            throw DomainException.Validation("squad.invalid_color", "Color must be one of the defined values.");
        }

        if (tempo is { } given && !Enum.IsDefined(given))
        {
            throw DomainException.Validation("squad.invalid_tempo", "Tempo must be one of the defined values.");
        }

        (Name, DistrictId, Color, Tempo) = (cleaned, districtId, color, tempo);
    }

    internal static void EnsureCanJoinAnother(int memberships)
    {
        if (memberships >= MaxMemberships)
        {
            throw SquadErrors.TooManyMemberships();
        }
    }

    private static void EnsureCanLeadAnother(int captaincies)
    {
        if (captaincies >= MaxCaptaincies)
        {
            throw SquadErrors.TooManyCaptaincies();
        }
    }
}

public class SquadMember
{
    public Guid SquadId { get; private set; }
    public Guid UserId { get; private set; }
    public SquadRole Role { get; private set; }
    public DateTimeOffset JoinedAt { get; private set; }

    /// <summary>Kaptan ya da yardımcı: maç açar, üye alır, kadroyu açıklar.</summary>
    public bool IsManager => Role is SquadRole.Captain or SquadRole.Deputy;

    private SquadMember() { } // EF Core

    internal SquadMember(Guid squadId, Guid userId, SquadRole role, DateTimeOffset now) =>
        (SquadId, UserId, Role, JoinedAt) = (squadId, userId, role, now);

    internal void Become(SquadRole role) => Role = role;
}

public class SquadRemoval
{
    public Guid SquadId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTimeOffset RemovedAt { get; private set; }

    private SquadRemoval() { } // EF Core

    internal SquadRemoval(Guid squadId, Guid userId, DateTimeOffset now) => (SquadId, UserId, RemovedAt) = (squadId, userId, now);
}
