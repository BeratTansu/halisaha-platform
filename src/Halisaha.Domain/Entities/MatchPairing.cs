using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Entities;

/// <summary>
/// İki takımın iki maçını bağlar (Karar 42-5). Kadro, yoklama, puan ve sohbet her maçın kendinde kalır; burada yalnızca ikisinin birlikte
/// karar verdiği şeyler var: saha tutuldu mu, saat ve saha değişikliği, skor. Yalnızca iki maç da kilitliyken değişir.
/// Kim sorusuna (takımın yöneticisi mi, 403) handler bakar; burası ne zaman ve ne (409).
/// </summary>
public class MatchPairing
{
    /// <summary>Saha hâlâ tutulmadıysa maça bu kadar kala hatırlatılır.</summary>
    public static readonly TimeSpan BookingReminderBefore = TimeSpan.FromHours(24);

    /// <summary>Öteki takım bu süre ses çıkarmazsa yazılan skor kabul edilir.</summary>
    public static readonly TimeSpan ScoreSilence = TimeSpan.FromHours(48);

    private readonly List<Match> _matches = [];

    public Guid Id { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Tam iki maç: <see cref="Match.PairingSide"/> A teklifi gönderen, B alan takım.</summary>
    public IReadOnlyCollection<Match> Matches => _matches;

    /// <summary>Sahayı tutacak taraf: sahayı kim getirdiyse.</summary>
    public Team BookedBy { get; private set; }

    public DateTimeOffset? VenueBookedAt { get; private set; }
    public DateTimeOffset? BookingReminderSentAt { get; private set; }

    /// <summary>Cevap bekleyen saat ve saha değişikliği; dördü birlikte dolu ya da boş.</summary>
    public Team? ChangeBy { get; private set; }
    public int? ChangeVenueId { get; private set; }
    public DateTimeOffset? ChangeStartsAt { get; private set; }
    public DateTimeOffset? ChangeProposedAt { get; private set; }

    /// <summary>Yazılan skor: A'nın ve B'nin golleri. Uzlaşınca iki maça da kendi yönünden yazılır.</summary>
    public Team? ScoreBy { get; private set; }
    public int? ScoreA { get; private set; }
    public int? ScoreB { get; private set; }
    public DateTimeOffset? ScoreProposedAt { get; private set; }
    public DateTimeOffset? ScoreAgreedAt { get; private set; }

    public bool HasPendingScore => ScoreBy is not null && ScoreAgreedAt is null;

    private MatchPairing() { } // EF Core

    /// <summary>Kabul edilen teklif iki maçı bağlar. İkisi de rakipli takım maçı, aynı saat, saha ve kaça kaç.</summary>
    /// <param name="venueIsBooked">Saha önceden tutulmuş (rakip arayan maç).</param>
    /// <param name="actorId">Teklifi kabul eden.</param>
    /// <param name="senders">Teklifi gönderen takımın yöneticileri: kabul edildiğini öğrenirler.</param>
    public static MatchPairing Join(
        Match a, Match b, Team bookedBy, bool venueIsBooked, Guid actorId, IReadOnlyCollection<Guid> senders, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        foreach (var match in new[] { a, b })
        {
            match.EnsureOpenAndNotStarted(now);
            if (match.PairingId is not null || match.SquadId is null || match.Type != Enums.MatchType.WithOpponent)
            {
                throw OfferErrors.AdClosed();
            }
        }

        if (a.SquadId == b.SquadId || a.StartsAt != b.StartsAt || a.VenueId != b.VenueId || a.TeamSize != b.TeamSize)
        {
            throw new InvalidOperationException($"Matches {a.Id} and {b.Id} are not the two sides of one game.");
        }

        if (a.Participations.Any(p => b.IsParticipant(p.PlayerId)))
        {
            throw OfferErrors.OnOtherSide();
        }

        var pairing = new MatchPairing
        {
            Id = Guid.NewGuid(), CreatedAt = now, BookedBy = bookedBy, VenueBookedAt = venueIsBooked ? now : null,
        };
        pairing._matches.AddRange([a, b]);
        a.Pair(pairing, Team.A);
        b.Pair(pairing, Team.B);
        Tell(a, senders, NotificationType.OpponentFound, actorId, now);
        foreach (var participation in b.Participations)
        {
            b.Notify(NotificationType.OpponentFound, participation.PlayerId, actorId, now);
        }

        return pairing;
    }

    public Match Of(Team side) => _matches.Single(m => m.PairingSide == side);

    /// <summary>"Sahayı tuttum": yalnızca sahayı getiren taraf. İkinci kez basmak bir şey değiştirmez.</summary>
    public void ConfirmVenue(Match mine, Guid actorId, IReadOnlyCollection<Guid> theirManagers, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(mine);
        mine.EnsureOpenAndNotStarted(now);
        if (SideOf(mine) != BookedBy)
        {
            throw OfferErrors.NotBooker();
        }

        if (VenueBookedAt is null)
        {
            VenueBookedAt = now;
            Tell(mine.Opponent!, theirManagers, NotificationType.VenueBooked, actorId, now);
        }
    }

    /// <summary>"Sahayı tuttun mu?" bir kez, sahayı tutacak takımın yöneticilerine. Son 24 saatte bağlanan maçta gitmez.</summary>
    public bool RemindBooking(IReadOnlyCollection<Guid> managers, DateTimeOffset now)
    {
        var match = Of(BookedBy);
        var dueAt = match.StartsAt - BookingReminderBefore;
        if (VenueBookedAt is not null || BookingReminderSentAt is not null || match.Status != MatchStatus.Open || match.HasStarted(now)
            || now < dueAt || CreatedAt > dueAt)
        {
            return false;
        }

        BookingReminderSentAt = now;
        Tell(match, managers, NotificationType.VenueBookingReminder, actorId: null, now);
        return true;
    }

    /// <summary>Saat ya da saha değişikliği önerir. Kendi önerisinin yerine yenisi geçer; karşınınki varken önce o cevaplanır.</summary>
    public void ProposeChange(
        Match mine, Guid actorId, int venueId, DateTimeOffset startsAt, IReadOnlyCollection<Guid> theirManagers, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(mine);
        var start = startsAt.ToUniversalTime();
        if (start == mine.StartsAt && venueId == mine.VenueId)
        {
            throw OfferErrors.NothingChanged();
        }

        Match.EnsureCanStartAt(start, now);
        mine.EnsureOpenAndNotStarted(now);
        if (ChangeBy is { } by && by != SideOf(mine))
        {
            throw OfferErrors.ChangePending();
        }

        (ChangeBy, ChangeVenueId, ChangeStartsAt, ChangeProposedAt) = (SideOf(mine), venueId, start, now);
        Tell(mine.Opponent!, theirManagers, NotificationType.MatchChangeProposed, actorId, now);
    }

    /// <summary>
    /// Karşının önerisini kabul eder: iki maç birlikte değişir, iki kadro ve cevap verenler haber alır. Saha yeniden "tutulacak" olur.
    /// </summary>
    /// <param name="waiting">İki maçta da kadroda olmayıp cevap ya da istek bırakmışlar, maça göre.</param>
    public void AcceptChange(Match mine, Guid actorId, IReadOnlyDictionary<Guid, IReadOnlyCollection<Guid>> waiting, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(mine);
        ArgumentNullException.ThrowIfNull(waiting);
        mine.EnsureOpenAndNotStarted(now);
        if (ChangeBy is not { } by || by == SideOf(mine))
        {
            throw OfferErrors.NoChange();
        }

        var (venueId, startsAt) = (ChangeVenueId!.Value, ChangeStartsAt!.Value);
        if (startsAt <= now)
        {
            throw OfferErrors.NoChange(); // önerilen saat cevap beklerken geçti
        }

        foreach (var match in _matches)
        {
            match.Reschedule(venueId, startsAt, actorId, waiting.GetValueOrDefault(match.Id) ?? [], now);
        }

        ForgetChange();
        (VenueBookedAt, BookingReminderSentAt) = (null, null);
    }

    /// <summary>Karşının önerisini reddeder (öneren yöneticiler haber alır) ya da kendi önerisini geri çeker (sessiz).</summary>
    public void DropChange(Match mine, Guid actorId, IReadOnlyCollection<Guid> theirManagers, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(mine);
        if (ChangeBy is not { } by)
        {
            throw OfferErrors.NoChange();
        }

        ForgetChange();
        if (by != SideOf(mine))
        {
            Tell(mine.Opponent!, theirManagers, NotificationType.MatchChangeRejected, actorId, now);
        }
    }

    /// <summary>
    /// Skoru yazar (Karar 42-7): ilk giren yazar, öteki onaylar. Karşının yazdığıyla aynıysa onay sayılır, farklıysa yeni öneri olur ve bu kez
    /// ilk yazan onaylar. İlk tamamlanmadan 14 gün sonra yazılamaz.
    /// </summary>
    public void ProposeScore(Match mine, Guid actorId, int us, int them, IReadOnlyCollection<Guid> theirManagers, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(mine);
        var side = SideOf(mine);
        var score = side == Team.A ? new MatchScore(us, them) : new MatchScore(them, us);
        if (mine.Status != MatchStatus.Completed)
        {
            throw StatsErrors.NotCompleted();
        }

        EnsureScoreOpen(now);
        if (ScoreBy is { } by && by != side && ScoreA == score.A && ScoreB == score.B)
        {
            Agree(actorId, now);
            return;
        }

        (ScoreBy, ScoreA, ScoreB, ScoreProposedAt) = (side, score.A, score.B, now);
        Tell(mine.Opponent!, theirManagers, NotificationType.ScoreProposed, actorId, now);
    }

    public void ApproveScore(Match mine, Guid actorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(mine);
        EnsureScoreOpen(now);
        if (ScoreBy is not { } by || by == SideOf(mine))
        {
            throw OfferErrors.NoScore();
        }

        Agree(actorId, now);
    }

    /// <summary>48 saat ses çıkmadı: yazılan skor kabul edilir. 14 günlük süre daha önce dolduysa maç skorsuz kalır.</summary>
    public bool AcceptSilence(DateTimeOffset now)
    {
        if (!HasPendingScore || ScoreProposedAt!.Value + ScoreSilence is var due && (now < due || due > ScoreDeadline))
        {
            return false;
        }

        Agree(actorId: null, now);
        return true;
    }

    /// <summary>Skor ne zamana kadar yazılır ve onaylanır; iki maç da tamamlanmadıysa <c>null</c>.</summary>
    public DateTimeOffset? ScoreDeadline => _matches.Min(m => m.CompletedAt) + MatchRules.StatsApprovalWindow;

    /// <summary>
    /// Bir taraf iptal etti (42-5): öteki maç durur ve yeniden rakip arar, kadrosu haber alır. Bağ çözülür, boş satırı temizlik siler.
    /// </summary>
    internal void Break(Match cancelled, DateTimeOffset now)
    {
        var other = cancelled.Opponent!;
        _matches.Clear();
        cancelled.Unpair();
        other.Unpair();
        other.LoseOpponent(now);
    }

    private void Agree(Guid? actorId, DateTimeOffset now)
    {
        ScoreAgreedAt = now;
        var (a, b) = (Of(Team.A), Of(Team.B));
        a.RecordScore(new MatchScore(ScoreA!.Value, ScoreB!.Value));
        b.RecordScore(new MatchScore(ScoreB!.Value, ScoreA!.Value));
        foreach (var match in _matches.Where(m => m.OrganizerUserId != actorId))
        {
            match.Notify(NotificationType.ScoreAgreed, match.OrganizerUserId, actorUserId: null, now);
        }
    }

    private void EnsureScoreOpen(DateTimeOffset now)
    {
        if (ScoreAgreedAt is not null)
        {
            throw OfferErrors.ScoreAgreed();
        }

        if (ScoreDeadline is not { } deadline)
        {
            throw StatsErrors.NotCompleted();
        }

        if (now > deadline)
        {
            throw StatsErrors.WindowClosed();
        }
    }

    private void ForgetChange() => (ChangeBy, ChangeVenueId, ChangeStartsAt, ChangeProposedAt) = (null, null, null, null);

    private Team SideOf(Match match) =>
        _matches.Contains(match) ? match.PairingSide!.Value : throw new InvalidOperationException($"Match {match.Id} is not in pairing {Id}.");

    private static void Tell(Match match, IReadOnlyCollection<Guid> managers, NotificationType type, Guid? actorId, DateTimeOffset now)
    {
        foreach (var userId in managers.Append(match.OrganizerUserId).Distinct())
        {
            match.Notify(type, userId, actorId, now);
        }
    }
}
