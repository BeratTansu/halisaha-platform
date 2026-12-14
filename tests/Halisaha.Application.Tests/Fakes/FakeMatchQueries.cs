using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Matches;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeMatchQueries : IMatchQueries
{
    /// <summary>Dilim 22: sıranın önemli olduğu testler (pozisyonlar kilitten sonra mı okundu) bağlar.</summary>
    public CallLog? Log { get; init; }

    public Dictionary<Guid, Halisaha.Domain.Enums.Position> PreferredPositions { get; } = [];

    /// <summary>Parti 2: (maç, katılım) → oyuncu; <see cref="Members"/> (maç, oyuncu) kadrodakiler.</summary>
    public Dictionary<(Guid MatchId, Guid ParticipationId), RosterMate> RosterMates { get; } = [];

    public HashSet<(Guid MatchId, Guid PlayerId)> Members { get; } = [];

    public Task<RosterMate?> FindRosterMateAsync(Guid matchId, Guid participationId, Guid actorId, CancellationToken cancellationToken)
    {
        Log?.Record("queries.roster_mate");
        return Task.FromResult(Members.Contains((matchId, actorId)) ? RosterMates.GetValueOrDefault((matchId, participationId)) : null);
    }

    public Task<IReadOnlyDictionary<Guid, Halisaha.Domain.Enums.Position>> GetPreferredPositionsAsync(Guid matchId, CancellationToken cancellationToken)
    {
        Log?.Record("queries.positions");
        return Task.FromResult<IReadOnlyDictionary<Guid, Halisaha.Domain.Enums.Position>>(PreferredPositions);
    }

    public MatchSnapshot? Single { get; set; }
    public Guid? ReceivedMatchId { get; private set; }
    public Guid? ReceivedViewerId { get; private set; }

    public Task<MatchSnapshot?> GetAsync(Guid matchId, Guid viewerId, CancellationToken cancellationToken)
    {
        (ReceivedMatchId, ReceivedViewerId) = (matchId, viewerId);
        return Task.FromResult(Single);
    }

    public MatchRosterResult? Roster { get; set; }

    public DateTimeOffset? ReceivedNow { get; private set; }

    public Task<MatchRosterResult?> GetRosterAsync(Guid matchId, Guid viewerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        (ReceivedMatchId, ReceivedViewerId, ReceivedNow) = (matchId, viewerId, now);
        return Task.FromResult(Roster);
    }

    public MatchAttendanceSnapshot? Attendance { get; set; }

    public Task<MatchAttendanceSnapshot?> GetAttendanceAsync(Guid matchId, CancellationToken cancellationToken) =>
        Task.FromResult(matchId == AttendanceMatchId ? Attendance : null);

    public Guid AttendanceMatchId { get; set; }

    public MatchRatingSnapshot? RatingSheet { get; set; }

    public Task<MatchRatingSnapshot?> GetRatingSheetAsync(Guid matchId, Guid raterId, CancellationToken cancellationToken) =>
        Task.FromResult(matchId == AttendanceMatchId ? RatingSheet : null);

    public List<MatchSearchRow> SearchRows { get; } = [];
    public MatchSearchCriteria? ReceivedCriteria { get; private set; }

    public Task<IReadOnlyList<MatchSearchRow>> SearchAsync(MatchSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ReceivedCriteria = criteria;
        return Task.FromResult<IReadOnlyList<MatchSearchRow>>(SearchRows.Take(criteria.Take).ToList());
    }
}
