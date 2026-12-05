using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Entities;

public class Match
{
    private readonly List<MatchParticipation> _participations = new();
    public IReadOnlyCollection<MatchParticipation> Participations => _participations;

    public Guid Id { get; private set; }
    public int VenueId { get; private set; }
    public Venue? Venue { get; private set; }
    public Guid OrganizerUserId { get; private set; }
    public MatchType Type { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public int Capacity { get; private set; }
    public int ExternalPlayerCount { get; private set; }
    public MatchStatus Status { get; private set; }
    public string? Description { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Organizatörün seçtiği diziliş (Dilim 16); boşsa kural seçer. Rakipli maçta yalnızca A.</summary>
    public Formation? FormationA { get; private set; }

    public Formation? FormationB { get; private set; }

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

        if (IsFull)
        {
            throw DomainException.Conflict("match.full", "The match is full.");
        }

        _participations.Add(new MatchParticipation(Id, playerId, now));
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
    }

    public bool IsWithoutResult(DateTimeOffset now)
    {
        return Status == MatchStatus.Open
            && now > StartsAt + MatchRules.CompletionWindow;
    }

    // Dilim 14: the windows moved to PostMatchWindows, so the match page's buttons read the same rule as these commands.
    public bool IsAttendanceOpen(DateTimeOffset now) => PostMatchWindows.Of(Status, CompletedAt, now).AttendanceOpen;

    public bool IsRatingOpen(DateTimeOffset now) => PostMatchWindows.Of(Status, CompletedAt, now).RatingOpen;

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

    public void UpdateCapacity(Guid actorId, int capacity, int externalPlayerCount, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);

        EnsureOpenAndNotStarted(now);

        ValidateCapacity(Type, capacity, externalPlayerCount, rosterCount: _participations.Count);

        var teamSizeBefore = TeamSize;
        Capacity = capacity;
        ExternalPlayerCount = externalPlayerCount;

        if (TeamSize != teamSizeBefore)
        {
            KeepLineupThatFits();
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

        if (plan.Placements.Any(p => !IsParticipant(p.PlayerId)))
        {
            throw LineupErrors.RosterChanged();
        }

        foreach (var team in teams)
        {
            var placed = plan.Placements.Where(p => p.Team == team).ToList();
            if (placed.Count > TeamSize)
            {
                throw LineupErrors.TeamFull();
            }

            if (placed.Any(p => !Enum.IsDefined(p.Line) || p.Order < 0 || p.Order >= formations[team].SlotsFor(p.Line)))
            {
                throw LineupErrors.InvalidSlot();
            }

            if (placed.Select(p => (p.Line, p.Order)).Distinct().Count() != placed.Count)
            {
                throw LineupErrors.SlotTaken();
            }
        }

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
            if (members.Count > TeamSize)
            {
                members.ForEach(p => p.ClearPlace());
            }
        }
    }

    public void Cancel(Guid actorId, DateTimeOffset now)
    {
        EnsureOrganizer(actorId);

        EnsureOpenAndNotStarted(now);

        Status = MatchStatus.Cancelled;

        CancelledAt = now;
    }

    public void Complete(Guid actorId, DateTimeOffset now)
    {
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

        Status = MatchStatus.Completed;
        CompletedAt = now;
        organizer.SetAttendance(Attendance.Present);
        // Completing the match declares the organizer's own attendance.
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
        DateTimeOffset now)
    {
        if (organizerUserId == Guid.Empty)
        {
            throw DomainException.Validation("match.organizer_required", "Organizer is required.");
        }

        if (now >= startsAt)
        {
            throw DomainException.Validation("match.start_in_past", "Match must start in the future.");
        }

        if (startsAt > now + MatchRules.MaxScheduleAhead)
        {
            throw DomainException.Validation(
                "match.start_too_far", $"Match must start within {MatchRules.MaxScheduleAhead.TotalDays} days.");
        }

        ValidateCapacity(type, capacity, externalPlayerCount, rosterCount: 1);

        // Blank text means "no description". The length rule lives only here (Karar 10); the database column is text.
        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (description?.Length > MatchRules.MaxDescriptionLength)
        {
            throw DomainException.Validation(
                "match.description_too_long", $"Description cannot be longer than {MatchRules.MaxDescriptionLength} characters.");
        }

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
            ExternalPlayerCount = externalPlayerCount,
            Description = description,
            Status = MatchStatus.Open,
            CreatedAt = now,
        };

        match._participations.Add(new MatchParticipation(match.Id, organizerUserId, now));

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
