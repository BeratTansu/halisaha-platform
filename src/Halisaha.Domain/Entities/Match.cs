using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Entities;

public class Match : INotificationSource
{
    private readonly List<MatchParticipation> _participations = new();
    public IReadOnlyCollection<MatchParticipation> Participations => _participations;

    private readonly List<MatchGuest> _guests = new();

    /// <summary>Dışarıdan gelenler (Dilim 17). Sırası <see cref="MatchGuest.Ordinal"/>.</summary>
    public IReadOnlyCollection<MatchGuest> Guests => _guests;

    // Bu değişiklikte doğan bildirimler (Dilim 21). Saklanmaz: kayıt anında Infrastructure alır ve aynı SaveChanges'ta
    // satır olarak yazar ("kural olayı doğurur, kayıt anı yazar"). Alan; özellik olsaydı EF bunu bir ilişki sanardı.
    private readonly List<Notification> _notifications = new();

    public Guid Id { get; private set; }
    public int VenueId { get; private set; }
    public Venue? Venue { get; private set; }
    public Guid OrganizerUserId { get; private set; }
    public MatchType Type { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public int Capacity { get; private set; }
    /// <summary>Dışarıdan gelen sayısı: +1 satırlarının sayısı (Dilim 17, G1); ayrıca saklanmaz.</summary>
    public int ExternalPlayerCount => _guests.Count;
    public MatchStatus Status { get; private set; }
    public string? Description { get; private set; }
    /// <summary>Kişi başı ücret, TL (Dilim 34). Boş: yazılmadı (ücretsiz demek değil). Yalnızca bilgi; ödeme uygulamanın dışında.</summary>
    public int? PricePerPlayer { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>"Her hafta" (Dilim 35). Yeni haftanın maçı açılınca burada kapanır, yenisinde açık başlar: zincirde en çok biri açık.</summary>
    public bool RepeatsWeekly { get; private set; }

    /// <summary>Haftalık zincirde önceki maç; elle açılan maçta boş.</summary>
    public Guid? PreviousMatchId { get; private set; }

    /// <summary>Haftayanın maçı açıldı. Bir kez olur: iş iki kez çalışsa da ikinci maç açılmaz.</summary>
    public DateTimeOffset? NextOpenedAt { get; private set; }

    /// <summary>"Maçın yaklaşıyor" gitti (Dilim 35), bir kez.</summary>
    public DateTimeOffset? ReminderSentAt { get; private set; }

    /// <summary>Maçın havası (Karar 42), isteğe bağlı. Yalnızca bilgi ve arama süzgeci.</summary>
    public Tempo? Tempo { get; private set; }

    /// <summary>
    /// Takım maçıysa takımı (Karar 42). Üyelere "var mısın?" sorulur, kadroyu yönetici seçer (<see cref="SquadRosters"/>); kapasite, yoklama,
    /// puan ve istatistik her maçtaki gibi.
    /// </summary>
    public Guid? SquadId { get; private set; }

    /// <summary>
    /// Aramada görünür ve başvuru alır mı. Takım maçı kapalı başlar: yerler önce üyelerin, boş kalanı yönetici ilana çıkarır. Yer dolunca
    /// kapanır; sonradan açılan yere kendiliğinden başvuru gelmez. Takımı olmayan maçta hep doğru.
    /// </summary>
    public bool IsListed { get; private set; } = true;

    /// <summary>Takım kadrosunun ilk açıklandığı an; boşsa üyeler hâlâ bekliyor.</summary>
    public DateTimeOffset? RosterAnnouncedAt { get; private set; }

    /// <summary>"Kadroyu seç" hatırlatması gitti, bir kez.</summary>
    public DateTimeOffset? RosterReminderSentAt { get; private set; }

    /// <summary>
    /// Sahası hazır takım maçı rakip arıyor (Karar 42, Paket 2): "Rakip bul"da görünür. Rakip bulununca boşalır, rakip iptal ederse yeniden dolar.
    /// </summary>
    public DateTimeOffset? SeeksOpponentSince { get; private set; }

    /// <summary>Rakip takımın maçıyla bağ; platformda rakibi yoksa boş.</summary>
    public Guid? PairingId { get; private set; }

    /// <summary>Bağdaki yarı: A teklifi gönderen, B alan. Kadrodaki A/B ile ilgisi yok (rakipli maçta kadro hep A).</summary>
    public Team? PairingSide { get; private set; }

    /// <summary>Yüklü değilse boş: bağlı maçı değiştiren komut onu <c>IMatchRepository</c>'den ikisi kilitli ve yüklü alır.</summary>
    public MatchPairing? Pairing { get; private set; }

    /// <summary>Rakip takımın maçı; bağ yoksa <c>null</c>.</summary>
    public Match? Opponent => PairingId is null
        ? null
        : (Pairing ?? throw new InvalidOperationException($"The pairing of match {Id} is not loaded.")).Matches.Single(m => m.Id != Id);

    /// <summary>Organizatörün seçtiği diziliş (Dilim 16); boşsa kural seçer. Rakipli maçta yalnızca A.</summary>
    public Formation? FormationA { get; private set; }

    public Formation? FormationB { get; private set; }

    /// <summary>
    /// Oynanan kadronun dizilişleri ve kaynağı (Dilim 22, N22-1). Maç tamamlanınca o anki saha (Plan) kaydedilir; organizatör
    /// "böyle oynadık" der ya da düzeltir (OrganizerConfirmed). Kaynak boşsa maç Dilim 22'den önce tamamlanmış, fotoğraf yok.
    /// </summary>
    public Formation? PlayedFormationA { get; private set; }

    public Formation? PlayedFormationB { get; private set; }

    public PlayedLineupSource? PlayedLineupSource { get; private set; }

    public bool HasPlayedLineup => PlayedLineupSource is not null;

    private readonly List<MatchMvp> _mvps = new();

    /// <summary>
    /// Maçın oyuncusu (Dilim 22, N22-8): açıklandığı an ve kazananlar (beraberlikte ortak). Açıklanma bir olay, bir kez saklanır;
    /// <see cref="MvpRevealedAt"/> doluysa ve liste boşsa oy yetmedi, MVP yok.
    /// </summary>
    public DateTimeOffset? MvpRevealedAt { get; private set; }

    public IReadOnlyCollection<MatchMvp> Mvps => _mvps;

    /// <summary>
    /// Skor (Dilim 30), isteğe bağlı: karma maçta A ve B takımı; rakipli maçta A biz, B rakip. İkisi birlikte dolu ya da boş.
    /// Yazan tek yer <see cref="StatsPolicy"/>.
    /// </summary>
    public int? ScoreA { get; private set; }

    public int? ScoreB { get; private set; }

    public MatchScore? Score => ScoreA is { } a && ScoreB is { } b ? new MatchScore(a, b) : null;

    internal void RecordScore(MatchScore score) => (ScoreA, ScoreB) = (score.A, score.B);

    private Match() { } // EF Core

    /// <summary>Bir takımın kişi sayısı ("7'ye 7"); kapasiteden hesaplanır, saklanmaz (Dilim 16).</summary>
    public int TeamSize => MatchSizes.TeamSizeOf(Type, Capacity);

    public int MissingPlayers => CountMissing(Capacity, ExternalPlayerCount, _participations.Count);

    /// <summary>The free-spot formula in one place: the entity and read queries (which don't load the roster) share it.</summary>
    public static int CountMissing(int capacity, int externalPlayerCount, int rosterCount) =>
        capacity - (externalPlayerCount + rosterCount);
    public bool IsFull => MissingPlayers <= 0;
    public bool HasStarted(DateTimeOffset now) => now >= StartsAt;
    public bool IsOrganizer(Guid userId) => OrganizerUserId == userId;
    public MatchState StateAt(DateTimeOffset now) => MatchStates.Of(Status, StartsAt, MissingPlayers, now);
    public bool IsParticipant(Guid playerId) => _participations.Any(p => p.PlayerId == playerId);
    public MatchParticipation? ParticipationOf(Guid playerId) => _participations.FirstOrDefault(p => p.PlayerId == playerId);

    /// <summary>
    /// Bu değişiklikte doğan bildirimleri verir ve listeyi boşaltır (Dilim 21). Tek okuyucu kayıt anıdır: ikinci çağrı boş döner,
    /// böylece aynı olay iki kez yazılmaz.
    /// </summary>
    public IReadOnlyList<Notification> TakeNotifications()
    {
        var taken = _notifications.ToList();
        _notifications.Clear();
        return taken;
    }

    /// <summary>Olayı yapan kendisine bildirim almaz (kendi işin, 21-3).</summary>
    internal void Notify(NotificationType type, Guid recipientUserId, Guid? actorUserId, DateTimeOffset now)
    {
        if (recipientUserId != actorUserId)
        {
            _notifications.Add(new Notification(recipientUserId, type, Id, actorUserId, now));
        }
    }

    internal void EnsureOpenAndNotStarted(DateTimeOffset now)
    {
        if (Status != MatchStatus.Open)
        {
            throw DomainException.Conflict("match.not_open", "The match is not open.");
        }

        if (HasStarted(now))
        {
            throw DomainException.Conflict("match.started", "The match has already started.");
        }
    }

    internal void AddParticipant(Guid playerId, DateTimeOffset now)
    {
        if (playerId == Guid.Empty)
        {
            throw MatchErrors.PlayerRequired();
        }

        EnsureOpenAndNotStarted(now);

        if (IsParticipant(playerId))
        {
            throw MatchErrors.AlreadyParticipant();
        }

        // Karar 42-1: aynı kişi iki tarafta birden oynayamaz. Kadroya giren her yol buradan geçer.
        if (Opponent?.IsParticipant(playerId) == true)
        {
            throw OfferErrors.OnOtherSide();
        }

        if (IsFull)
        {
            throw DomainException.Conflict("match.full", "The match is full.");
        }

        _participations.Add(new MatchParticipation(Id, playerId, now));
        CloseListingIfFull();
    }

    private void CloseListingIfFull()
    {
        if (SquadId is not null && IsFull)
        {
            IsListed = false;
        }
    }

    public void Withdraw(Guid playerId, DateTimeOffset now)
    {
        if (IsOrganizer(playerId))
        {
            throw DomainException.Conflict("match.organizer_cannot_withdraw", "The organizer cannot leave the match; cancel it instead.");
        }

        var participation = ParticipationOf(playerId)
            ?? throw DomainException.Conflict("match.not_participant", "The player is not in the match.");

        EnsureOpenAndNotStarted(now);

        _participations.Remove(participation);

        // Yer açıldı: bunu bilmesi gereken organizatör (21-3 B). Hesap silmeden doğan ayrılma da buradan geçer (21-4 A).
        Notify(NotificationType.PlayerLeft, OrganizerUserId, playerId, now);
    }

    /// <summary>
    /// Organizatör bir oyuncuyu kadrodan çıkarır (Dilim 16, Karar 19 madde 8). Sıra: Kim (403) → Ne zaman (409, maç açık ve
    /// başlamamış) → Ne: kendisi (409 <c>match.organizer_cannot_be_removed</c>), kadroda değil (404). İsteğin durumu
    /// <see cref="RequestPolicy.RemoveFromRoster"/>'da.
    /// </summary>
    internal void RemoveParticipant(Guid actorId, Guid playerId, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);
        EnsureOpenAndNotStarted(now);

        if (IsOrganizer(playerId))
        {
            throw DomainException.Conflict("match.organizer_cannot_be_removed", "The organizer cannot remove himself; cancel the match instead.");
        }

        var participation = ParticipationOf(playerId)
            ?? throw DomainException.NotFound("match.participant_not_found", "The player is not in the roster.");

        _participations.Remove(participation);

        Notify(NotificationType.RemovedFromRoster, playerId, actorId, now);
    }

    public bool IsWithoutResult(DateTimeOffset now)
    {
        return Status == MatchStatus.Open
            && now > StartsAt + MatchRules.CompletionWindow;
    }

    // Dilim 14: the windows moved to PostMatchWindows, so the match page's buttons read the same rule as these commands.
    public bool IsAttendanceOpen(DateTimeOffset now) => PostMatchWindows.Of(Status, CompletedAt, now).AttendanceOpen;

    public bool IsRatingOpen(DateTimeOffset now) => PostMatchWindows.Of(Status, CompletedAt, now).RatingOpen;

    /// <summary>MVP oyu (Dilim 22): tamamlanmış, 48 saat geçmemiş ve sonuç henüz açıklanmamış. Bağlı maçta pencere ortak (Karar 42-7).</summary>
    public bool IsMvpVotingOpen(DateTimeOffset now) =>
        MvpRevealedAt is null && Status == MatchStatus.Completed && MvpWindow?.IsOpenAt(now) == true;

    internal MvpWindow? MvpWindow => Rules.MvpWindow.Of(CompletedAt, PairingId is not null, Opponent?.CompletedAt);

    /// <summary>
    /// MVP sonucunu açıklar (Dilim 22, N22-8), zamanı geldiyse: herkes oy verdi ya da pencere kapandı. Bir kez olur: açıklanmışsa
    /// ya da zamanı gelmediyse hiçbir şey yapmaz ve false döner. Kazanan üyeler bildirim alır (aktörsüz); +1'e bildirim yok.
    /// </summary>
    /// <param name="matchVotes">Bu maçın bütün oyları.</param>
    public bool RevealMvp(IReadOnlyCollection<MvpVote> matchVotes, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(matchVotes);
        MvpPolicy.EnsureVotesOf(this, matchVotes);

        if (MvpRevealedAt is not null || Status != MatchStatus.Completed || CompletedAt is not { } completedAt)
        {
            return false;
        }

        var window = Rules.MvpWindow.Of(completedAt, PairingId is not null, Opponent?.CompletedAt)!.Value;
        if (now < window.OpensAt || (now <= window.ClosesAt && !MvpPolicy.EveryoneVoted(this, matchVotes)))
        {
            return false;
        }

        // Bağlı maçta tek sonuç: kazanan kendi maçına yazılır (iki yere yazılsa iki MVP sayılırdı), açıklanma ikisine de.
        var winners = MvpPolicy.Winners(this, matchVotes);
        foreach (var match in Opponent is { } opponent ? [this, opponent] : new[] { this })
        {
            match.MvpRevealedAt = now;
            foreach (var winner in winners.Where(w => MvpPolicy.IsOwn(match, w)))
            {
                match._mvps.Add(new MatchMvp(winner));
                if (winner.PlayerId is { } playerId)
                {
                    match.Notify(NotificationType.MvpAwarded, playerId, actorUserId: null, now);
                }
            }
        }

        return true;
    }

    /// <summary>
    /// "Kaça kaç?" değişir (Dilim 16). Sıra <see cref="UpdateCapacity"/> ile aynı: Kim → Ne zaman → Ne; büyüklüğün aralığı
    /// "Ne" kısmında (403 ve 409, 400'den önce gelir).
    /// </summary>
    public void UpdateTeamSize(Guid actorId, int teamSize, int externalPlayerCount, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);
        EnsureOpenAndNotStarted(now);
        UpdateCapacity(actorId, MatchSizes.CapacityOf(Type, teamSize), externalPlayerCount, now);
    }

    /// <summary>Dilim 17: +1'ler listeyle (ad, pozisyon; Id'li olan kalır, olmayan eklenir, listede olmayan çıkar).</summary>
    public void UpdateTeamSize(Guid actorId, int teamSize, IReadOnlyList<GuestEntry> guests, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);
        EnsureOpenAndNotStarted(now);
        UpdateCapacity(actorId, MatchSizes.CapacityOf(Type, teamSize), guests, now);
    }

    /// <summary>Yalnızca sayı (Dilim 16'nın sözleşmesi): ilk N +1 kalır, eksikse adsız +1 eklenir.</summary>
    public void UpdateCapacity(Guid actorId, int capacity, int externalPlayerCount, DateTimeOffset now) =>
        UpdateCapacity(actorId, capacity, externalPlayerCount, guests: null, now);

    public void UpdateCapacity(Guid actorId, int capacity, IReadOnlyList<GuestEntry> guests, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(guests);
        UpdateCapacity(actorId, capacity, guests.Count, guests, now);
    }

    // Sayı ya da liste: sıra her ikisinde aynı (Kim → Ne zaman → Ne); liste sayı doğrulandıktan sonra kurulur.
    private void UpdateCapacity(Guid actorId, int capacity, int guestCount, IReadOnlyList<GuestEntry>? guests, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);

        EnsureOpenAndNotStarted(now);

        if (PairingId is not null && capacity != Capacity)
        {
            throw OfferErrors.NeedsAgreement();
        }

        ValidateCapacity(Type, capacity, guestCount, rosterCount: _participations.Count);
        var described = Describe(guests ?? KeepFirst(guestCount), existing: _guests);

        var teamSizeBefore = TeamSize;
        Capacity = capacity;
        ReplaceGuests(described);

        if (TeamSize != teamSizeBefore)
        {
            KeepLineupThatFits();
        }
    }

    private IReadOnlyList<GuestEntry> KeepFirst(int count)
    {
        var kept = _guests.OrderBy(g => g.Ordinal).Take(count).Select(g => new GuestEntry(g.Id, g.DisplayName, g.Position));
        return [.. kept, .. Enumerable.Repeat(GuestEntry.Anonymous, Math.Max(0, count - _guests.Count))];
    }

    /// <summary>
    /// +1 listesini doğrular ve adları kısaltır, hiçbir şeyi değiştirmeden (ilk değişiklikten önce bütün kontroller): bilinmeyen
    /// Id 409 <c>match.guest_not_found</c> (liste bayat, istemci yeniden okur), aynı Id iki kez 400, ad kuralı 400.
    /// </summary>
    private static List<(MatchGuest? Existing, string? Name, Position? Position)> Describe(
        IReadOnlyList<GuestEntry> guests, IReadOnlyCollection<MatchGuest> existing)
    {
        var ids = guests.Where(g => g.Id is not null).Select(g => g.Id!.Value).ToList();
        if (ids.Distinct().Count() != ids.Count)
        {
            throw DomainException.Validation("match.duplicate_guest", "The same guest appears twice.");
        }

        var result = new List<(MatchGuest?, string?, Position?)>();
        foreach (var entry in guests)
        {
            if (entry.Position is { } position && !Enum.IsDefined(position))
            {
                throw DomainException.Validation("match.invalid_guest_position", "Guest position must be one of the defined values.");
            }

            var match = entry.Id is { } id
                ? existing.FirstOrDefault(g => g.Id == id) ?? throw DomainException.Conflict("match.guest_not_found", "The guest is no longer in the match.")
                : null;
            result.Add((match, GuestNames.Shorten(entry.Name), entry.Position));
        }

        return result;
    }

    private void ReplaceGuests(IReadOnlyList<(MatchGuest? Existing, string? Name, Position? Position)> described)
    {
        var kept = described.Where(d => d.Existing is not null).Select(d => d.Existing!).ToHashSet();
        _guests.RemoveAll(g => !kept.Contains(g));
        var next = _guests.Count == 0 ? 1 : _guests.Max(g => g.Ordinal) + 1;
        foreach (var (existing, name, position) in described)
        {
            if (existing is not null)
            {
                existing.Describe(name, position);
            }
            else
            {
                _guests.Add(new MatchGuest(Id, next++, name, position));
            }
        }
    }

    /// <summary>
    /// Kadro düzenini kaydeder (Dilim 16). Sıra: Kim (403) → Ne zaman (409) → Ne: rakip yarısı, diziliş, aynı oyuncu iki kez,
    /// kadroda olmayan (409 <c>lineup.roster_changed</c>), takım dolu, yer yok, aynı yer. Her kontrol ilk değişiklikten önce;
    /// hata olursa hiçbir şey değişmez. Düzende olmayan kadro oyuncusunun yeri silinir, kural seçer.
    /// </summary>
    public void ArrangeLineup(Guid actorId, LineupPlan plan, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(plan);
        EnsureOrganizer(actorId);
        EnsureOpenAndNotStarted(now);

        var formations = Validate(plan);

        FormationA = formations[Team.A];
        FormationB = formations.GetValueOrDefault(Team.B);
        foreach (var participation in _participations)
        {
            var placement = plan.Placements.FirstOrDefault(p => p.PlayerId == participation.PlayerId);
            if (placement is null)
            {
                participation.ClearPlace();
            }
            else
            {
                participation.Place(placement.Team, placement.Line, placement.Order);
            }
        }

        foreach (var guest in _guests)
        {
            if (plan.Guests.FirstOrDefault(p => p.GuestId == guest.Id) is { } placement)
            {
                guest.Place(placement.Team, placement.Line, placement.Order);
            }
            else
            {
                guest.ClearPlace();
            }
        }
    }

    /// <summary>
    /// Taslak bir düzenin kaydedilmeden kontrolü (Dilim 25: elle değiştirilen taslağın denge puanı). <c>PUT …/lineup</c>'ın
    /// reddettiğini aynı hatayla reddeder; kim ve ne zaman kontrolleri çağıranın (<see cref="EnsureCanBalance"/>).
    /// </summary>
    public void EnsureValidLineup(LineupPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        _ = Validate(plan);
    }

    /// <summary>
    /// Bir düzenin "Ne" kontrolleri (Dilim 16; Dilim 22'de oynanan kadro da kullanır): rakip yarısı, diziliş, aynı oyuncu iki kez,
    /// kadroda olmayan (409), takım dolu, yer yok, aynı yer. Hiçbir şeyi değiştirmez; takım başına dizilişi verir.
    /// </summary>
    private Dictionary<Team, Formation> Validate(LineupPlan plan)
    {
        var teams = Type == MatchType.WithOpponent ? new[] { Team.A } : [Team.A, Team.B];
        if (Type == MatchType.WithOpponent && (plan.FormationB is not null || plan.Placements.Any(p => p.Team != Team.A)))
        {
            throw LineupErrors.OpponentHalf();
        }

        var formations = new Dictionary<Team, Formation>();
        foreach (var team in teams)
        {
            var formation = (team == Team.A ? plan.FormationA : plan.FormationB) ?? throw LineupErrors.FormationRequired();
            if (!Formations.Fits(formation, TeamSize))
            {
                throw LineupErrors.InvalidFormation();
            }

            formations[team] = formation;
        }

        if (plan.Placements.Select(p => p.PlayerId).Distinct().Count() != plan.Placements.Count)
        {
            throw LineupErrors.DuplicatePlayer();
        }

        if (plan.Guests.Select(p => p.GuestId).Distinct().Count() != plan.Guests.Count)
        {
            throw LineupErrors.DuplicatePlayer();
        }

        if (Type == MatchType.WithOpponent && plan.Guests.Any(p => p.Team != Team.A))
        {
            throw LineupErrors.OpponentHalf();
        }

        if (plan.Placements.Any(p => !IsParticipant(p.PlayerId)) || plan.Guests.Any(p => _guests.All(g => g.Id != p.GuestId)))
        {
            throw LineupErrors.RosterChanged();
        }

        foreach (var team in teams)
        {
            // Oyuncular ve +1'ler aynı yerleri paylaşır: takım dolu mu, yer var mı, aynı yer iki kez mi, hepsine birlikte bakılır.
            var placed = plan.Placements.Where(p => p.Team == team).Select(p => (p.Line, p.Order))
                .Concat(plan.Guests.Where(p => p.Team == team).Select(p => (p.Line, p.Order)))
                .ToList();
            if (placed.Count > TeamSize)
            {
                throw LineupErrors.TeamFull();
            }

            if (placed.Any(p => !Enum.IsDefined(p.Line) || p.Order < 0 || p.Order >= formations[team].SlotsFor(p.Line)))
            {
                throw LineupErrors.InvalidSlot();
            }

            if (placed.Distinct().Count() != placed.Count)
            {
                throw LineupErrors.SlotTaken();
            }
        }

        return formations;
    }

    /// <summary>
    /// Takım dengeleme yapılabilir mi (Dilim 18, karar 18-8). Sıra: Kim (403) → Ne zaman (409) → Ne: yalnızca karma maçta (iş kuralı)
    /// ve en az iki üyeyle (409). Dengeleme maçı değiştirmez: önerinin kaydı <see cref="ArrangeLineup"/> ile olur, aynı kurallarla.
    /// </summary>
    public void EnsureCanBalance(Guid actorId, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);
        EnsureOpenAndNotStarted(now);

        if (Type != MatchType.Mixed)
        {
            throw LineupErrors.BalanceMixedOnly();
        }

        if (_participations.Count < 2)
        {
            throw LineupErrors.BalanceTooFew();
        }
    }

    /// <summary>"Otomatiğe dön" (Dilim 16): bütün düzen silinir, sahayı yine kural kurar.</summary>
    public void ResetLineup(Guid actorId, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);
        EnsureOpenAndNotStarted(now);

        (FormationA, FormationB) = (null, null);
        foreach (var participation in _participations)
        {
            participation.ClearPlace();
        }

        foreach (var guest in _guests)
        {
            guest.ClearPlace();
        }
    }

    /// <summary>
    /// Takım büyüklüğü değişince (karar V6): yeni kataloğa uymayan diziliş silinir; takımı yeni büyüklüğe sığmayan oyuncuların
    /// o takımdaki yerleri silinir. Sığanların takımı ve hattı korunur; yeri kalmayan sırayı kural düzeltir.
    /// </summary>
    private void KeepLineupThatFits()
    {
        if (FormationA is { } a && !Formations.Fits(a, TeamSize))
        {
            FormationA = null;
        }

        if (FormationB is { } b && !Formations.Fits(b, TeamSize))
        {
            FormationB = null;
        }

        foreach (var team in new[] { Team.A, Team.B })
        {
            var members = _participations.Where(p => p.Team == team).ToList();
            var guests = _guests.Where(g => g.Team == team).ToList();
            if (members.Count + guests.Count > TeamSize)
            {
                members.ForEach(p => p.ClearPlace());
                guests.ForEach(g => g.ClearPlace());
            }
        }
    }

    // Açarken ve düzenlerken (Dilim 38) aynı üç kural.
    internal static void EnsureCanStartAt(DateTimeOffset startsAt, DateTimeOffset now)
    {
        if (now >= startsAt)
        {
            throw DomainException.Validation("match.start_in_past", "Match must start in the future.");
        }

        if (startsAt > now + MatchRules.MaxScheduleAhead)
        {
            throw DomainException.Validation(
                "match.start_too_far", $"Match must start within {MatchRules.MaxScheduleAhead.TotalDays} days.");
        }
    }

    // Blank text means "no description". The length rule lives only here (Karar 10); the database column is text.
    private static string? CleanDescription(string? description)
    {
        var cleaned = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        return cleaned?.Length > MatchRules.MaxDescriptionLength
            ? throw DomainException.Validation(
                "match.description_too_long", $"Description cannot be longer than {MatchRules.MaxDescriptionLength} characters.")
            : cleaned;
    }

    private static void EnsureValidPrice(int? pricePerPlayer)
    {
        if (pricePerPlayer is < MatchRules.MinPricePerPlayer or > MatchRules.MaxPricePerPlayer)
        {
            throw DomainException.Validation(
                "match.invalid_price",
                $"Price per player must be between {MatchRules.MinPricePerPlayer} and {MatchRules.MaxPricePerPlayer}.");
        }
    }

    private static void EnsureValidTempo(Tempo? tempo)
    {
        if (tempo is { } given && !Enum.IsDefined(given))
        {
            throw DomainException.Validation("match.invalid_tempo", "Tempo must be one of the defined values.");
        }
    }

    // ---- Takım maçı (Karar 42). Kim ve ne zaman soruları SquadRosters'ta; burası yalnızca maçın kendi hâlini korur. ----

    /// <summary>Yeni açılan maçı takıma bağlar; bir kez.</summary>
    internal void BelongTo(Guid squadId)
    {
        if (SquadId is not null || squadId == Guid.Empty)
        {
            throw new InvalidOperationException($"Match {Id} cannot be bound to team {squadId}.");
        }

        (SquadId, IsListed) = (squadId, false);
    }

    internal void AnnounceRoster(bool listOpenSpots, DateTimeOffset now)
    {
        RosterAnnouncedAt ??= now;
        IsListed = listOpenSpots && !IsFull;
    }

    /// <summary>Kadrodan çıkarır, haber vererek; istekle girmemiş üye için (<see cref="RemoveParticipant"/> organizatörün komutudur).</summary>
    internal void DropFromRoster(Guid playerId, Guid actorId, DateTimeOffset now)
    {
        _participations.Remove(ParticipationOf(playerId)!);
        Notify(NotificationType.RemovedFromRoster, playerId, actorId, now);
    }

    /// <summary>
    /// Organizatör değişir. <paramref name="oldLeaves"/>: eskisi maçtan da çıkar (hesabı gitti ya da takımdan ayrıldı), yeni organizatör
    /// kadroda değilse onun boşalan yerine girer; organizatör her zaman kadrodadır.
    /// </summary>
    internal void HandOver(Guid successor, bool oldLeaves, DateTimeOffset now)
    {
        if (oldLeaves)
        {
            _participations.Remove(ParticipationOf(OrganizerUserId)!);
        }

        if (!IsParticipant(successor))
        {
            AddParticipant(successor, now);
        }

        OrganizerUserId = successor;
        Notify(NotificationType.MatchHandedOver, successor, actorUserId: null, now);
    }

    internal void MarkRosterReminded(DateTimeOffset now) => RosterReminderSentAt = now;

    /// <summary>Düzenlenebilir mi (Dilim 38): Kim (403) → Ne zaman (409, açık ve başlamamış).</summary>
    public void EnsureCanEdit(Guid actorId, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);
        EnsureOpenAndNotStarted(now);
    }

    /// <summary>
    /// Maçı düzenler (Dilim 38): saha, başlangıç, açıklama ve ücret. Tür ve kişi sayısı burada değil: tür değişmez, sayı
    /// <see cref="UpdateTeamSize(Guid, int, int, DateTimeOffset)"/>'da. Kadro ve istekler kalır; saat, saha ya da ücret değiştiyse kadrodakiler ve cevap bekleyenler
    /// haber alır (açıklama sessiz). Saat ileri alınıp hatırlatma anı yeniden gelecekse hatırlatma bir kez daha gider.
    /// </summary>
    /// <param name="pendingPlayers">Bekleyen başvuru ve davetlerin oyuncuları: eski saate göre istemiş ya da çağrılmışlardı.</param>
    public void Edit(
        Guid actorId, int venueId, DateTimeOffset startsAt, string? description, int? pricePerPlayer,
        IReadOnlyCollection<Guid> pendingPlayers, DateTimeOffset now, Tempo? tempo = null)
    {
        ArgumentNullException.ThrowIfNull(pendingPlayers);
        EnsureCanEdit(actorId, now);
        var newStart = startsAt.ToUniversalTime();
        if (newStart != StartsAt)
        {
            EnsureCanStartAt(newStart, now);
        }

        // Karar 42-5: rakiple ortak olan tek taraflı değişmez. Açıklama, ücret ve tempo her maçın kendinin.
        if (PairingId is not null && (newStart != StartsAt || venueId != VenueId))
        {
            throw OfferErrors.NeedsAgreement();
        }

        var cleaned = CleanDescription(description);
        EnsureValidPrice(pricePerPlayer);
        EnsureValidTempo(tempo);

        var tell = newStart != StartsAt || venueId != VenueId || pricePerPlayer != PricePerPlayer;
        MoveTo(venueId, newStart, now);
        (Description, PricePerPlayer, Tempo) = (cleaned, pricePerPlayer, tempo);
        if (tell)
        {
            TellChanged(actorId, pendingPlayers, now);
        }
    }

    /// <summary>Rakiple anlaşılan yeni saat ve saha (Karar 42-5); iki maçta aynı anda, <see cref="MatchPairing.AcceptChange"/> çağırır.</summary>
    internal void Reschedule(int venueId, DateTimeOffset startsAt, Guid actorId, IReadOnlyCollection<Guid> waiting, DateTimeOffset now)
    {
        MoveTo(venueId, startsAt, now);
        TellChanged(actorId, waiting, now);
    }

    // Saat ileri alınıp hatırlatma anı yeniden gelecekse hatırlatma bir kez daha gider.
    private void MoveTo(int venueId, DateTimeOffset startsAt, DateTimeOffset now)
    {
        if (startsAt != StartsAt && now < startsAt - MatchRules.ReminderBefore)
        {
            ReminderSentAt = null;
        }

        if (startsAt != StartsAt && now < startsAt - SquadRosters.ReminderBefore)
        {
            RosterReminderSentAt = null;
        }

        (VenueId, StartsAt) = (venueId, startsAt);
    }

    private void TellChanged(Guid actorId, IReadOnlyCollection<Guid> waiting, DateTimeOffset now)
    {
        foreach (var playerId in _participations.Select(p => p.PlayerId).Union(waiting))
        {
            Notify(NotificationType.MatchChanged, playerId, actorId, now);
        }
    }

    // ---- Rakip (Karar 42, Paket 2). ----

    /// <summary>Sahası hazır maçı "Rakip bul"a koyar ya da çeker. Kim sorusuna (yönetici mi) handler bakar.</summary>
    public void SeekOpponent(bool seek, DateTimeOffset now)
    {
        EnsureOpenAndNotStarted(now);
        if (SquadId is null || Type != MatchType.WithOpponent || PairingId is not null)
        {
            throw OfferErrors.CannotSeek();
        }

        SeeksOpponentSince = seek ? SeeksOpponentSince ?? now : null;
    }

    internal void Pair(MatchPairing pairing, Team side) => (Pairing, PairingId, PairingSide, SeeksOpponentSince) = (pairing, pairing.Id, side, null);

    internal void Unpair() => (Pairing, PairingId, PairingSide) = (null, null, null);

    internal void LoseOpponent(DateTimeOffset now)
    {
        SeeksOpponentSince = now;
        foreach (var participation in _participations)
        {
            Notify(NotificationType.OpponentLost, participation.PlayerId, actorUserId: null, now);
        }
    }

    /// <summary>
    /// Tekrarı açar ya da kapatır (Dilim 35). Sıra: Kim (403) → Ne zaman (409: haftayanın maçı açıldıysa anahtar onda; açmak için maç
    /// çok eskiyse). İptal edilen haftada da çalışır: iptal o haftanındır, tekrar sürer.
    /// </summary>
    public void SetRepeatsWeekly(Guid actorId, bool repeats, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);

        if (NextOpenedAt is not null)
        {
            throw WeeklyErrors.NextAlreadyOpened();
        }

        if (repeats && !RepeatsWeekly && now > StartsAt + WeeklyMatches.CanStartRepeatingFor)
        {
            throw WeeklyErrors.TooLate();
        }

        RepeatsWeekly = repeats;
    }

    /// <summary>
    /// Haftayanın maçını açar (Dilim 35), zamanı geldiyse; değilse <c>null</c> ve hiçbir şey değişmez. Saha, tür, kişi sayısı, açıklama ve
    /// ücret aynı; +1'ler taşınmaz (gelip gelmeyecekleri sorulmadı, boşuna yer tutarlar). Kadroda yalnızca organizatör.
    /// </summary>
    public Match? OpenNextWeek(DateTimeOffset now)
    {
        if (!RepeatsWeekly || NextOpenedAt is not null || now < StartsAt + WeeklyMatches.OpensAfterStart)
        {
            return null;
        }

        var next = Create(OrganizerUserId, VenueId, Type, WeeklyMatches.NextStart(StartsAt, now), Capacity, 0, Description, now, PricePerPlayer, Tempo);
        if (SquadId is { } squadId)
        {
            next.BelongTo(squadId);
        }

        (next.RepeatsWeekly, next.PreviousMatchId) = (true, Id);
        (RepeatsWeekly, NextOpenedAt) = (false, now);
        next.Notify(NotificationType.WeeklyOpened, OrganizerUserId, actorUserId: null, now);
        return next;
    }

    /// <summary>
    /// Yeni hafta açılamıyor (Dilim 35): tekrar kapanır. Saha kapandıysa organizatör öğrenir; hesabı etkin değilse haber verilecek kimse yok.
    /// </summary>
    public void StopRepeating(bool tellOrganizer, DateTimeOffset now)
    {
        if (!RepeatsWeekly)
        {
            return;
        }

        RepeatsWeekly = false;
        if (tellOrganizer)
        {
            Notify(NotificationType.WeeklyStopped, OrganizerUserId, actorUserId: null, now);
        }
    }

    /// <summary>
    /// "Maçın yaklaşıyor" (Dilim 35), bir kez: başlamasına <see cref="MatchRules.ReminderBefore"/> kalınca kadrodaki herkese (organizatöre
    /// de), haftalık soruya cevap vermeyenlere de "cevabın bekleniyor". O süreden daha geç açılan maçta gitmez: herkes yeni haber aldı.
    /// </summary>
    /// <param name="unanswered">Haftalık soruya henüz cevap vermeyenler.</param>
    public bool Remind(IReadOnlyCollection<Guid> unanswered, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(unanswered);
        var dueAt = StartsAt - MatchRules.ReminderBefore;
        if (ReminderSentAt is not null || Status != MatchStatus.Open || HasStarted(now) || now < dueAt || CreatedAt > dueAt)
        {
            return false;
        }

        ReminderSentAt = now;
        foreach (var participation in _participations)
        {
            Notify(NotificationType.MatchReminder, participation.PlayerId, actorUserId: null, now);
        }

        foreach (var playerId in unanswered.Where(id => !IsFull && !IsParticipant(id)))
        {
            Notify(NotificationType.WeeklyCallReminder, playerId, OrganizerUserId, now);
        }

        return true;
    }

    /// <param name="alsoTell">Takım maçında "varım" deyip kadroda olmayanlar: akşamlarını ayırmışlardı.</param>
    public void Cancel(Guid actorId, DateTimeOffset now, IReadOnlyCollection<Guid>? alsoTell = null)
    {
        EnsureOrganizer(actorId);

        EnsureOpenAndNotStarted(now);

        Status = MatchStatus.Cancelled;

        CancelledAt = now;

        // Kadrodaki herkes (organizatör kendisi hariç; Notify onu zaten atlar). Bekleyen başvuru ve davet sahipleri
        // bildirilmez: istekleri listede "kapandı" görünür (Karar 9). Hesap silmeden doğan iptal de buradan geçer (21-4 A).
        foreach (var playerId in _participations.Select(p => p.PlayerId).Union(alsoTell ?? []))
        {
            Notify(NotificationType.MatchCancelled, playerId, actorId, now);
        }

        if (PairingId is not null)
        {
            _ = Opponent;
            Pairing!.Break(this, now);
        }

        SeeksOpponentSince = null;
    }

    /// <summary>
    /// Organizatör maçı tamamlar. Dilim 22 (N22-1 A): o anki saha (organizatörün düzeni ya da kuralın dizdiği; ekranda gördüğü)
    /// oynanan kadro olarak kaydedilir, kaynağı Plan. Kural tercih edilen pozisyonları ister: profil maçın dışında, handler verir.
    /// </summary>
    /// <param name="preferredPositions">Kadrodaki her oyuncunun tercih ettiği pozisyon. Eksik oyuncu programlama hatası.</param>
    public void Complete(Guid actorId, IReadOnlyDictionary<Guid, Position> preferredPositions, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(preferredPositions);
        EnsureOrganizer(actorId);

        if (Status != MatchStatus.Open)
        {
            throw DomainException.Conflict("match.not_open", "The match is not open.");
        }

        if (now < StartsAt)
        {
            throw DomainException.Conflict("match.not_started", "The match has not started yet.");
        }

        if (now > StartsAt + MatchRules.CompletionWindow)
        {
            throw DomainException.Conflict("match.completion_window_closed", "The completion window for this match has closed.");
        }

        // Look the organizer up before changing anything, so a broken invariant can't leave the match half-completed.
        var organizer = ParticipationOf(OrganizerUserId)
            ?? throw new InvalidOperationException($"Match {Id} has no participation for its organizer.");

        var played = PlanAsShown(preferredPositions);

        Status = MatchStatus.Completed;
        CompletedAt = now;
        organizer.SetAttendance(Attendance.Present);
        // Completing the match declares the organizer's own attendance.

        RecordPlayed(played, Enums.PlayedLineupSource.Plan);
    }

    /// <summary>
    /// "Böyle mi oynadınız?" (Dilim 22, N22-1 C). <paramref name="correction"/> boşsa "evet, böyle oynadık": fotoğraf aynı kalır,
    /// kaynağı OrganizerConfirmed olur. Doluysa düzeltme: aynı kurallarla (rakip yarısı, diziliş, yer) ve herkesin bir yeri olmalı.
    /// Sıra: Kim (403) → Ne zaman (409: tamamlanmış, yoklama penceresi açık, fotoğraf var) → Ne (400 / 409).
    /// Tekrar yapılabilir; son gelen geçerli.
    /// </summary>
    public void ConfirmPlayedLineup(Guid actorId, LineupPlan? correction, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);

        if (Status != MatchStatus.Completed)
        {
            throw LineupErrors.PlayedNotCompleted();
        }

        if (!IsAttendanceOpen(now))
        {
            throw LineupErrors.PlayedWindowClosed();
        }

        if (!HasPlayedLineup)
        {
            throw LineupErrors.PlayedMissing();
        }

        if (correction is not null)
        {
            var formations = Validate(correction);
            if (_participations.Any(p => correction.Placements.All(c => c.PlayerId != p.PlayerId))
                || _guests.Any(g => correction.Guests.All(c => c.GuestId != g.Id)))
            {
                throw LineupErrors.PlayedIncomplete();
            }

            // Dilim 30: takım değiştiren oyuncunun onaylı golü yeni takımının skoruna sığmalı.
            StatsPolicy.EnsureStillFits(this, correction);

            RecordPlayed(correction with { FormationA = formations[Team.A], FormationB = formations.GetValueOrDefault(Team.B) },
                Enums.PlayedLineupSource.OrganizerConfirmed);
            return;
        }

        PlayedLineupSource = Enums.PlayedLineupSource.OrganizerConfirmed;
    }

    /// <summary>
    /// Sahanın ekrandaki hâli, yer yer (Dilim 22): kadro okuma sorgusunun sırasıyla (<see cref="RosterOrder"/>) kurala verilir,
    /// böylece fotoğraf organizatörün tamamlarken gördüğü sahanın aynısı olur.
    /// </summary>
    private LineupPlan PlanAsShown(IReadOnlyDictionary<Guid, Position> preferredPositions)
    {
        var roster = RosterOrder.Sort(_participations, OrganizerUserId);
        var guests = _guests.OrderBy(g => g.Ordinal).ToList();
        var players = roster.Select((p, i) => new LineupPlayer(
                i,
                preferredPositions.TryGetValue(p.PlayerId, out var position)
                    ? position
                    : throw new InvalidOperationException($"No preferred position for player {p.PlayerId} of match {Id}."),
                p.Team, p.Line, p.SlotOrder))
            .ToList();
        var lineup = Lineups.Arrange(Type, Capacity,
            [.. guests.Select((g, i) => new LineupGuest(i, g.Position, g.Team, g.Line, g.SlotOrder))], players, FormationA, FormationB);

        var placements = new List<LineupPlacement>();
        var guestPlacements = new List<GuestPlacement>();
        foreach (var team in lineup.Teams)
        {
            foreach (var line in team.Slots.GroupBy(s => s.Line))
            {
                foreach (var (slot, order) in line.Select((s, i) => (s, i)))
                {
                    if (slot.PlayerIndex is { } player)
                    {
                        placements.Add(new LineupPlacement(roster[player].PlayerId, team.Team, slot.Line, order));
                    }
                    else if (slot.GuestIndex is { } guest)
                    {
                        guestPlacements.Add(new GuestPlacement(guests[guest].Id, team.Team, slot.Line, order));
                    }
                }
            }
        }

        return new LineupPlan(
            lineup.Teams[0].Formation,
            lineup.HasOpponent ? null : lineup.Teams.Single(t => t.Team == Team.B).Formation,
            placements,
            guestPlacements);
    }

    private void RecordPlayed(LineupPlan plan, Enums.PlayedLineupSource source)
    {
        PlayedFormationA = plan.FormationA;
        PlayedFormationB = plan.FormationB;
        PlayedLineupSource = source;
        foreach (var placement in plan.Placements)
        {
            ParticipationOf(placement.PlayerId)!.RecordPlayed(placement.Team, placement.Line, placement.Order);
        }

        foreach (var placement in plan.Guests)
        {
            _guests.Single(g => g.Id == placement.GuestId).RecordPlayed(placement.Team, placement.Line, placement.Order);
        }
    }

    public void RecordAttendance(Guid actorId, Guid playerId, Attendance attendance, DateTimeOffset now)
    {
        // Shape
        if (playerId == Guid.Empty)
        {
            throw MatchErrors.PlayerRequired();
        }

        if (attendance is not (Attendance.Present or Attendance.Absent))
        {
            throw DomainException.Validation("attendance.invalid_value", "Attendance must be Present or Absent.");
        }

        // Who
        EnsureOrganizer(actorId);

        // When
        if (Status != MatchStatus.Completed)
        {
            throw DomainException.Conflict("attendance.match_not_completed", "Attendance can only be recorded for a completed match.");
        }

        if (!IsAttendanceOpen(now))
        {
            throw DomainException.Conflict("attendance.window_closed", "The attendance window for this match has closed.");
        }

        // What
        if (IsOrganizer(playerId))
        {
            throw DomainException.Validation("attendance.cannot_record_organizer", "The organizer's attendance is set when the match is completed.");
        }

        var participation = ParticipationOf(playerId)
            ?? throw DomainException.Conflict("match.not_participant", "The player is not in the match.");

        participation.SetAttendance(attendance);

        // Dilim 30: "golünü ve asistini yaz", bir kez. Maç tamamlanınca değil "geldi" olunca: öncesinde yazamaz (yalnızca gelen yazar).
        if (attendance == Attendance.Present && HasPlayedLineup && participation.StatsRequestedAt is null)
        {
            participation.MarkStatsRequested(now);
            Notify(NotificationType.StatsRequested, playerId, actorId, now);
        }
    }

    /// <summary>
    /// Davet önerisi (Dilim 20): yalnızca organizatör (403) ve yalnızca açık, başlamamış maçta (409). Yazmaz; davetin kendisi yine
    /// <see cref="Rules.RequestPolicy.Invite"/>'tan geçer.
    /// </summary>
    public void EnsureCanSuggestInvitations(Guid actorId, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);
        EnsureOpenAndNotStarted(now);
    }

    internal void EnsureOrganizer(Guid actorId)
    {
        if (!IsOrganizer(actorId))
        {
            throw MatchErrors.NotOrganizer();
        }
    }

    public static Match Create(
        Guid organizerUserId,
        int venueId,
        MatchType type,
        DateTimeOffset startsAt,
        int capacity,
        int externalPlayerCount,
        string? description,
        DateTimeOffset now,
        int? pricePerPlayer = null,
        Tempo? tempo = null)
    {
        return Create(organizerUserId, venueId, type, startsAt, capacity, externalPlayerCount, guests: null, description, now, pricePerPlayer, tempo);
    }

    /// <summary>Dilim 17: +1'ler adı ve pozisyonuyla (ikisi de isteğe bağlı). Yeni maçta Id'li +1 olmaz (409).</summary>
    public static Match Create(
        Guid organizerUserId,
        int venueId,
        MatchType type,
        DateTimeOffset startsAt,
        int capacity,
        IReadOnlyList<GuestEntry> guests,
        string? description,
        DateTimeOffset now,
        int? pricePerPlayer = null,
        Tempo? tempo = null)
    {
        ArgumentNullException.ThrowIfNull(guests);
        return Create(organizerUserId, venueId, type, startsAt, capacity, guests.Count, guests, description, now, pricePerPlayer, tempo);
    }

    private static Match Create(
        Guid organizerUserId,
        int venueId,
        MatchType type,
        DateTimeOffset startsAt,
        int capacity,
        int guestCount,
        IReadOnlyList<GuestEntry>? guests,
        string? description,
        DateTimeOffset now,
        int? pricePerPlayer = null,
        Tempo? tempo = null)
    {
        if (organizerUserId == Guid.Empty)
        {
            throw DomainException.Validation("match.organizer_required", "Organizer is required.");
        }

        EnsureCanStartAt(startsAt, now);
        ValidateCapacity(type, capacity, guestCount, rosterCount: 1);
        var described = Describe(guests ?? [.. Enumerable.Repeat(GuestEntry.Anonymous, guestCount)], existing: []);

        description = CleanDescription(description);
        EnsureValidPrice(pricePerPlayer);
        EnsureValidTempo(tempo);

        var match = new Match
        {
            Id = Guid.NewGuid(),
            VenueId = venueId,
            OrganizerUserId = organizerUserId,
            Type = type,
            // All times are stored in UTC (Karar 7). Normalizing here means a caller can never store an offset;
            // Npgsql would also refuse to write a timestamptz with a non-zero offset.
            StartsAt = startsAt.ToUniversalTime(),
            Capacity = capacity,
            Description = description,
            PricePerPlayer = pricePerPlayer,
            Tempo = tempo,
            Status = MatchStatus.Open,
            CreatedAt = now,
        };

        match._participations.Add(new MatchParticipation(match.Id, organizerUserId, now));
        match.ReplaceGuests(described);

        return match;
    }

    private static void ValidateCapacity(
        MatchType type,
        int capacity,
        int externalPlayerCount,
        int rosterCount)
    {
        if (!Enum.IsDefined(type))
        {
            throw DomainException.Validation("match.invalid_type", "Match type must be one of the defined values.");
        }

        if (capacity is < MatchRules.MinCapacity or > MatchRules.MaxCapacity)
        {
            throw DomainException.Validation("match.invalid_capacity", $"Capacity must be between {MatchRules.MinCapacity} and {MatchRules.MaxCapacity}.");
        }

        if (type == MatchType.Mixed && capacity % 2 != 0)
        {
            throw DomainException.Validation("match.mixed_capacity_odd", "Mixed match capacity must be even.");
        }

        if (externalPlayerCount < 0)
        {
            throw DomainException.Validation("match.invalid_external_count", "External player count cannot be negative.");
        }

        if (externalPlayerCount > capacity - rosterCount)
        {
            throw DomainException.Conflict("match.capacity_exceeded", "Capacity cannot be less than the players already in the match.");
        }
    }
}
