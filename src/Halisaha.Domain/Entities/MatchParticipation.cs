using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Entities;

public class MatchParticipation
{
    public Guid Id { get; private set; }
    public Guid MatchId { get; private set; }
    public Guid PlayerId { get; private set; }
    public Team? Team { get; private set; }

    /// <summary>Organizatörün koyduğu hat (Dilim 16); boşsa hattı kural seçer.</summary>
    public Position? Line { get; private set; }

    /// <summary>Hattaki sıra, soldan, 0'dan (Dilim 16). <see cref="Line"/> ile birlikte dolu ya da boş.</summary>
    public int? SlotOrder { get; private set; }
    public Attendance Attendance { get; private set; }
    public DateTimeOffset JoinedAt { get; private set; }

    private MatchParticipation() { } // EF Core

    internal MatchParticipation(Guid matchId, Guid playerId, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        MatchId = matchId;
        PlayerId = playerId;
        JoinedAt = now;
        Attendance = Attendance.NotRecorded;
    }

    internal void SetTeam(Team team) => Team = team;

    internal void Place(Team team, Position line, int order) => (Team, Line, SlotOrder) = (team, line, order);

    internal void ClearPlace() => (Team, Line, SlotOrder) = (null, null, null);
    internal void SetAttendance(Attendance attendance) => Attendance = attendance;
}