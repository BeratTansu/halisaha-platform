using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Entities;

/// <summary>Teklifin maçı: ne zaman, nerede, kaça kaç, ne kadar.</summary>
public sealed record OfferTerms(int VenueId, DateTimeOffset StartsAt, int TeamSize, int? PricePerPlayer, Tempo? Tempo);

/// <summary>Teklif gönderilirken okunan gerçekler.</summary>
/// <param name="SentPending">Gönderen takımın cevap bekleyen teklifleri.</param>
/// <param name="PendingBetween">Bu iki takım arasında, iki yönden birinde bekleyen teklif var.</param>
/// <param name="LastRejectedAt">Alan takımın gönderenin doğrudan teklifini en son reddettiği an.</param>
/// <param name="CaptainsBlocked">İki kaptan arasında, iki yönden birinde engel var.</param>
public sealed record OfferFacts(int SentPending, bool PendingBetween, DateTimeOffset? LastRejectedAt, bool CaptainsBlocked);

/// <summary>
/// Bir takımdan ötekine maç teklifi (Karar 42-4). İlana (<see cref="AdId"/>), rakip arayan maça (<see cref="MatchId"/>) ya da doğrudan
/// gider. 48 saat ya da maça bir saat kalana kadar geçerli; "doldu" hesaplanır. İlk kabul geçerli: çakışanlar kapanır.
/// Hata sırası: Şekil (400) → Kim (403/404) → Ne (409).
/// </summary>
public class SquadOffer
{
    public const int MaxPendingPerSquad = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(48);

    /// <summary>Maça bu kadar kala teklif gönderilmez ve kabul edilmez.</summary>
    public static readonly TimeSpan ClosesBefore = TimeSpan.FromHours(1);

    /// <summary>Doğrudan teklif reddedilince aynı takıma bu kadar yeni teklif gitmez.</summary>
    public static readonly TimeSpan WaitAfterRejection = TimeSpan.FromDays(7);

    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public Guid Id { get; private set; }
    public Guid FromSquadId { get; private set; }
    public Guid ToSquadId { get; private set; }

    /// <summary>Gönderen yönetici: kabul edilirse kendi takımının maçını o yürütür.</summary>
    public Guid SentById { get; private set; }

    public Guid? AdId { get; private set; }

    /// <summary>Alan takımın rakip arayan maçı; kabulde yeni maç açılmaz, bu maç bağlanır.</summary>
    public Guid? MatchId { get; private set; }

    public int VenueId { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public int TeamSize { get; private set; }
    public int? PricePerPlayer { get; private set; }
    public Tempo? Tempo { get; private set; }
    public SquadOfferStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? RespondedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public OfferTerms Terms => new(VenueId, StartsAt, TeamSize, PricePerPlayer, Tempo);

    /// <summary>İlansız ve maçsız: 7 günlük bekleme yalnızca bunda.</summary>
    public bool IsDirect => AdId is null && MatchId is null;

    private SquadOffer() { } // EF Core

    public bool IsOpenAt(DateTimeOffset now) => Status == SquadOfferStatus.Pending && now < ExpiresAt;

    /// <summary>Doğrudan teklif: daha önce oynanan takıma ya da onun teklif bağlantısıyla (buna handler bakar).</summary>
    public static SquadOffer SendDirect(Squad from, Squad to, Guid actorId, OfferTerms terms, OfferFacts facts, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(facts);
        EnsureCanSend(from, to, actorId, terms, facts, now);
        if (facts.LastRejectedAt is { } at && now < at + WaitAfterRejection)
        {
            throw OfferErrors.Unavailable();
        }

        return Create(from, to, actorId, terms, adId: null, matchId: null, now);
    }

    public static SquadOffer SendToAd(Squad from, Squad to, Guid actorId, SquadAd ad, OfferTerms terms, OfferFacts facts, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(ad);
        EnsureCanSend(from, to, actorId, terms, facts, now);
        if (ad.SquadId != to.Id || !ad.IsOpenAt(now))
        {
            throw OfferErrors.AdClosed();
        }

        return Create(from, to, actorId, terms, ad.Id, matchId: null, now);
    }

    /// <summary>"Varız": sahası hazır maça. Şartlar maçınkidir, yalnızca kendi kişi başı ücretimiz bizim.</summary>
    public static SquadOffer SendToMatch(Squad from, Squad to, Guid actorId, Match match, int? pricePerPlayer, OfferFacts facts, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        if (match.SquadId != to.Id || match.SeeksOpponentSince is null)
        {
            throw OfferErrors.AdClosed();
        }

        var terms = new OfferTerms(match.VenueId, match.StartsAt, match.TeamSize, pricePerPlayer ?? match.PricePerPlayer, match.Tempo);
        EnsureCanSend(from, to, actorId, terms, facts, now);
        return Create(from, to, actorId, terms, adId: null, match.Id, now);
    }

    /// <summary>
    /// "Başka saat öner": bu teklif kapanır, ters yönde yenisi doğar. Ret sayılmaz (beklemeyi başlatmaz). Rakip arayan maça gelen teklife
    /// yapılamaz: saat o maçın saatidir, önce maç düzenlenir.
    /// </summary>
    public SquadOffer Counter(Squad from, Squad to, Guid actorId, OfferTerms terms, OfferFacts facts, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(facts);
        EnsureReceiver(to, actorId, now);
        if (MatchId is not null)
        {
            throw OfferErrors.CannotCounter();
        }

        EnsureCanSend(to, from, actorId, terms, facts with { PendingBetween = false }, now);
        (Status, RespondedAt) = (SquadOfferStatus.Countered, now);
        return Create(to, from, actorId, terms, adId: null, matchId: null, now);
    }

    /// <summary>Kabulün ilk yarısı: teklif hâlâ açık mı, kabul eden alan takımın yöneticisi mi ve göndericinin kendisi değil mi.</summary>
    public void Accept(Squad from, Squad to, Guid actorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(from);
        EnsureReceiver(to, actorId, now);
        if (from.IsClosed)
        {
            throw OfferErrors.NotFound();
        }

        if (actorId == SentById)
        {
            throw OfferErrors.SamePerson();
        }

        (Status, RespondedAt) = (SquadOfferStatus.Accepted, now);
    }

    /// <summary>Nedensiz ret; yalnızca gönderen öğrenir.</summary>
    public void Reject(Squad from, Squad to, Guid actorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(from);
        EnsureReceiver(to, actorId, now);
        (Status, RespondedAt) = (SquadOfferStatus.Rejected, now);
        if (from.MemberOf(SentById) is not null)
        {
            from.Tell(NotificationType.SquadOfferRejected, SentById, actorId, now);
        }
    }

    /// <summary>Gönderen takımın herhangi bir yöneticisi geri çeker.</summary>
    public void Withdraw(Squad from, Guid actorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(from);
        if (from.Id != FromSquadId || from.IsClosed || from.MemberOf(actorId) is null)
        {
            throw OfferErrors.NotFound();
        }

        from.EnsureManager(actorId);
        EnsureOpen(now);
        (Status, RespondedAt) = (SquadOfferStatus.Withdrawn, now);
    }

    /// <summary>Başka bir teklif kabul edildi, bu artık olamaz.</summary>
    /// <param name="from">Gönderen takım; haber ona gider. Kabul eden taraf kendi yaptığını bilir, orada <c>null</c>.</param>
    public void CloseAsTaken(Squad? from, DateTimeOffset now)
    {
        if (Status != SquadOfferStatus.Pending)
        {
            return;
        }

        var wasOpen = IsOpenAt(now);
        (Status, RespondedAt) = (SquadOfferStatus.Closed, now);
        if (wasOpen && from?.MemberOf(SentById) is not null)
        {
            from.Tell(NotificationType.SquadOfferClosed, SentById, actorUserId: null, now);
        }
    }

    private void EnsureReceiver(Squad to, Guid actorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(to);
        // Teklifin iki ucunda olmayan için teklif yoktur; takımın sıradan üyesi 403 alır.
        if (to.Id != ToSquadId || to.IsClosed || to.MemberOf(actorId) is null)
        {
            throw OfferErrors.NotFound();
        }

        to.EnsureManager(actorId);
        EnsureOpen(now);
    }

    private void EnsureOpen(DateTimeOffset now)
    {
        if (!IsOpenAt(now))
        {
            throw OfferErrors.NotOpen();
        }
    }

    private static void EnsureCanSend(Squad from, Squad to, Guid actorId, OfferTerms terms, OfferFacts facts, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(facts);

        // Maçı açarken de geçerli olan kurallar (süre, ücret, kaça kaç, tempo): kabulde değil burada söylenir, "taslak" maç kaydedilmez.
        _ = Match.Create(actorId, terms.VenueId, MatchType.WithOpponent, terms.StartsAt, MatchSizes.CapacityOf(MatchType.WithOpponent, terms.TeamSize),
            externalPlayerCount: 0, description: null, now, terms.PricePerPlayer, terms.Tempo);

        from.EnsureManager(actorId);
        if (from.Id == to.Id)
        {
            throw OfferErrors.SameSquad();
        }

        if (to.IsClosed)
        {
            throw SquadErrors.NotFound();
        }

        if (terms.StartsAt - ClosesBefore <= now)
        {
            throw OfferErrors.TooLate();
        }

        // Engel ve "az önce reddetti" aynı cevap: hangisi olduğu söylenmez.
        if (facts.CaptainsBlocked)
        {
            throw OfferErrors.Unavailable();
        }

        if (facts.PendingBetween)
        {
            throw OfferErrors.AlreadyPending();
        }

        if (facts.SentPending >= MaxPendingPerSquad)
        {
            throw OfferErrors.TooManyPending();
        }
    }

    private static SquadOffer Create(Squad from, Squad to, Guid actorId, OfferTerms terms, Guid? adId, Guid? matchId, DateTimeOffset now)
    {
        var startsAt = terms.StartsAt.ToUniversalTime();
        var (byAge, byStart) = (now + Lifetime, startsAt - ClosesBefore);
        foreach (var manager in to.Managers)
        {
            to.Tell(NotificationType.SquadOfferReceived, manager, actorId, now);
        }

        return new SquadOffer
        {
            Id = Guid.NewGuid(), FromSquadId = from.Id, ToSquadId = to.Id, SentById = actorId, AdId = adId, MatchId = matchId, VenueId = terms.VenueId,
            StartsAt = startsAt, TeamSize = terms.TeamSize, PricePerPlayer = terms.PricePerPlayer, Tempo = terms.Tempo,
            Status = SquadOfferStatus.Pending, CreatedAt = now, ExpiresAt = byAge < byStart ? byAge : byStart,
        };
    }
}
