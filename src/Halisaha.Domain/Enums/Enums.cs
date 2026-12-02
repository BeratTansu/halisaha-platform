namespace Halisaha.Domain.Enums;

public enum Position { Goalkeeper = 1, Defender = 2, Midfielder = 3, Forward = 4 }

public enum MatchType { Mixed = 1, WithOpponent = 2 }

public enum MatchStatus { Open = 1, Completed = 2, Cancelled = 3 }

/// <summary>
/// What a user sees about a match at a given moment. Not stored: computed from <see cref="MatchStatus"/>, the start time,
/// the free spots and the current time (see <c>MatchStates.Of</c>). A stored copy would go stale the minute a match starts.
/// </summary>
public enum MatchState { Open = 1, Full = 2, Started = 3, WithoutResult = 4, Completed = 5, Cancelled = 6 }

public enum RequestType { Application = 1, Invitation = 2 }

public enum RequestStatus { Pending = 1, Accepted = 2, Rejected = 3, Withdrawn = 4 }

public enum Team { A = 1, B = 2 }

public enum Attendance { NotRecorded = 0, Present = 1, Absent = 2 }