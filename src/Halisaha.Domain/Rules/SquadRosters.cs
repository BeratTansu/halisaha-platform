using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Takım maçının kadrosu (Karar 42-6): bütün üyelere "var mısın?" sorulur, "varım" yer garantisi değildir, kadroyu yönetici seçer ve
/// açıklar. Sonradan açılan yere kendiliğinden kimse girmez. Takımın her yöneticisi seçebilir; yoklama ve gol onayı organizatörde kalır.
/// Hata sırası: Kim (403) → Ne zaman (409) → Ne (409). Bütün kontroller ilk değişiklikten önce.
/// </summary>
public static class SquadRosters
{
    /// <summary>Kadro bu kadar kala hâlâ açıklanmadıysa yöneticiler hatırlatılır.</summary>
    public static readonly TimeSpan ReminderBefore = TimeSpan.FromHours(48);

    /// <summary>Takımın iki maçı arasında en az bu kadar olmalı.</summary>
    public static readonly TimeSpan MinGap = TimeSpan.FromHours(2);

    /// <summary>Yeni maçı takıma bağlar ve üyelere sorar. Organizatör zaten kadrodadır, ona sorulmaz.</summary>
    /// <param name="members">Hesabı etkin üyeler.</param>
    public static void Open(Match match, Squad squad, IReadOnlyCollection<Guid> members, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(members);
        squad.EnsureManager(match.OrganizerUserId);
        if (match.SquadId is null)
        {
            match.BelongTo(squad.Id);
        }

        EnsureSameSquad(match, squad);
        foreach (var playerId in members.Where(id => squad.MemberOf(id) is not null && !match.IsParticipant(id)))
        {
            match.Notify(NotificationType.SquadMatchCall, playerId, match.OrganizerUserId, now);
        }
    }

    /// <summary>
    /// "Varım" ya da "yokum". Maç başlayana kadar değişir. Kadrodaki "yokum" derse maçtan çıkar (organizatör haber alır). Yeni cevapta
    /// yeni satır döner, eskisi yerinde değişir.
    /// </summary>
    public static SquadAnswer Answer(Match match, Squad squad, Guid playerId, SquadAnswer? existing, bool isComing, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(squad);
        EnsureSameSquad(match, squad);
        if (squad.IsClosed || squad.MemberOf(playerId) is null)
        {
            throw SquadErrors.NotMemberOfMatch();
        }

        match.EnsureOpenAndNotStarted(now);
        // Karar 42-1: karşının kadrosundaysa önce oradan çıkmalı (karşının organizatörü çıkamaz, takımında kalır).
        if (isComing && match.Opponent?.IsParticipant(playerId) == true)
        {
            throw OfferErrors.OnOtherSide();
        }

        if (!isComing && match.IsParticipant(playerId))
        {
            match.Withdraw(playerId, now); // organizatör: 409, önce devretmeli ya da iptal etmeli
        }

        if (existing is null)
        {
            return new SquadAnswer(match.Id, playerId, isComing, now);
        }

        existing.Change(isComing, now);
        return existing;
    }

    /// <summary>
    /// Kadroyu açıklar ya da değiştirir. Dışarıdan gelenler (başvurusu ya da daveti kabul edilenler) listede değildir ve yerinde kalır;
    /// onları organizatör ayrıca çıkarır. İlk açıklamada seçilmeyenler de haber alır, sonrakilerde yalnızca giren ve çıkan.
    /// </summary>
    /// <param name="chosen">Kadrodaki üyeler; organizatör yazılmasa da kadrodadır.</param>
    /// <param name="coming">Bugün "varım" diyen üyeler.</param>
    /// <param name="listOpenSpots">Boş kalan yer ilana çıksın mı.</param>
    public static void Announce(
        Match match, Squad squad, Guid actorId, IReadOnlyCollection<Guid> chosen, IReadOnlySet<Guid> coming, bool listOpenSpots, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(coming);
        EnsureCanManage(match, squad, actorId);
        match.EnsureOpenAndNotStarted(now);

        var wanted = chosen.Append(match.OrganizerUserId).ToHashSet();
        var onRoster = match.Participations.Select(p => p.PlayerId).ToHashSet();
        if (wanted.Any(id => !onRoster.Contains(id) && !(coming.Contains(id) && squad.MemberOf(id) is not null)))
        {
            throw SquadErrors.NotComing();
        }

        var leaving = onRoster.Where(id => !wanted.Contains(id) && squad.MemberOf(id) is not null).ToList();
        var entering = wanted.Where(id => !onRoster.Contains(id)).ToList();
        if (match.ExternalPlayerCount + onRoster.Count - leaving.Count + entering.Count > match.Capacity)
        {
            throw Common.DomainException.Conflict("match.full", "The match is full.");
        }

        var first = match.RosterAnnouncedAt is null;
        foreach (var playerId in leaving)
        {
            match.DropFromRoster(playerId, actorId, now);
        }

        foreach (var playerId in entering)
        {
            match.AddParticipant(playerId, now);
            match.Notify(NotificationType.SquadRosterChosen, playerId, actorId, now);
        }

        if (first)
        {
            foreach (var playerId in coming.Where(id => !match.IsParticipant(id) && !leaving.Contains(id) && squad.MemberOf(id) is not null))
            {
                match.Notify(NotificationType.SquadRosterNotChosen, playerId, actorId, now);
            }
        }

        match.AnnounceRoster(listOpenSpots, now);
    }

    /// <summary>
    /// Maçı takımın başka bir yöneticisine devreder; devreden kadroda kalır, isterse sonra çıkar. Kadroda olmayan yönetici için boş yer
    /// gerekir (409 <c>match.full</c>). Yapabilen: maçın organizatörü ve kaptan (organizatöre ulaşılamıyorsa).
    /// </summary>
    public static void HandOver(Match match, Squad squad, Guid actorId, Guid successor, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(squad);
        EnsureSameSquad(match, squad);
        if (!match.IsOrganizer(actorId) && (squad.IsClosed || squad.CaptainId != actorId))
        {
            throw SquadErrors.NotCaptain();
        }

        match.EnsureOpenAndNotStarted(now);
        if (!squad.IsManager(successor))
        {
            throw SquadErrors.SuccessorNotManager();
        }

        if (!match.IsOrganizer(successor))
        {
            match.HandOver(successor, oldLeaves: false, now);
        }
    }

    /// <summary>
    /// Takımdan çıkan kişi, başlamamış takım maçından da çıkar (42-8). Organizatörse maç kadrodaki bir yöneticiye, yoksa kaptana geçer.
    /// Takımdan önce çıkmış (ya da rolünü kaybetmiş) olmalı.
    /// </summary>
    public static void LeaveWithSquad(Match match, Squad squad, Guid playerId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(squad);
        EnsureSameSquad(match, squad);
        if (squad.IsManager(playerId))
        {
            throw new InvalidOperationException($"Player {playerId} still manages team {squad.Id}.");
        }

        if (match.IsOrganizer(playerId))
        {
            var managers = squad.Managers;
            var onRoster = managers.Where(match.IsParticipant).ToList();
            match.HandOver(onRoster.Count > 0 ? onRoster[0] : squad.CaptainId, oldLeaves: true, now);
        }
        else if (match.IsParticipant(playerId))
        {
            match.Withdraw(playerId, now);
        }
    }

    /// <summary>"Kadroyu seç" (bir kez): maça 48 saat kala kadro açıklanmadıysa yöneticilere. Daha geç açılan maçta gitmez.</summary>
    public static bool Remind(Match match, IReadOnlyCollection<Guid> managers, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(managers);
        var dueAt = match.StartsAt - ReminderBefore;
        if (match.SquadId is null || match.RosterAnnouncedAt is not null || match.RosterReminderSentAt is not null
            || match.Status != MatchStatus.Open || match.HasStarted(now) || now < dueAt || match.CreatedAt > dueAt)
        {
            return false;
        }

        match.MarkRosterReminded(now);
        foreach (var manager in managers)
        {
            match.Notify(NotificationType.SquadRosterReminder, manager, actorUserId: null, now);
        }

        return true;
    }

    private static void EnsureCanManage(Match match, Squad squad, Guid actorId)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(squad);
        EnsureSameSquad(match, squad);
        if (!match.IsOrganizer(actorId) && (squad.IsClosed || !squad.IsManager(actorId)))
        {
            throw SquadErrors.NotManager();
        }
    }

    private static void EnsureSameSquad(Match match, Squad squad)
    {
        if (match.SquadId != squad.Id)
        {
            throw new InvalidOperationException($"Match {match.Id} does not belong to team {squad.Id}.");
        }
    }
}
