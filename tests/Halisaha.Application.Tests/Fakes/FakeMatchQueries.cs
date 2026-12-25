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

    /// <summary>Dilim 37: girişsiz sayfa.</summary>
    public PublicMatchRow? PublicMatch { get; set; }

    public Task<PublicMatchRow?> GetPublicAsync(Guid matchId, CancellationToken cancellationToken) => Task.FromResult(PublicMatch);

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
        // Dilim 34: çevre araması ayrı tutulur; ReceivedCriteria hep asıl arama.
        if (criteria.Area is AroundDistrict or RestOfProvince)
        {
            NearbyCriteria = criteria;
            return Task.FromResult<IReadOnlyList<MatchSearchRow>>(NearbyRows.Take(criteria.Take).ToList());
        }

        ReceivedCriteria = criteria;
        return Task.FromResult<IReadOnlyList<MatchSearchRow>>(SearchRows.Take(criteria.Take).ToList());
    }

    public List<MatchSearchRow> NearbyRows { get; } = [];
    public MatchSearchCriteria? NearbyCriteria { get; private set; }
    public DistrictCentre? Centre { get; set; }
    public List<MatchStartCount> Starts { get; } = [];
    public (SearchArea Area, DateTimeOffset Now, DateTimeOffset Until)? ReceivedCount { get; private set; }

    public Task<IReadOnlyList<MatchStartCount>> CountStartsAsync(
        SearchArea area, DateTimeOffset now, DateTimeOffset until, Halisaha.Domain.Enums.Tempo? tempo, CancellationToken cancellationToken)
    {
        ReceivedCount = (area, now, until);
        return Task.FromResult<IReadOnlyList<MatchStartCount>>(Starts);
    }

    public Task<DistrictCentre?> GetDistrictCentreAsync(int districtId, CancellationToken cancellationToken) => Task.FromResult(Centre);
}
