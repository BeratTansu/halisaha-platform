using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Abstractions.Squads;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Queries.Squads;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Bellekteki takımlar; kilitleri kaydeder.</summary>
public sealed class FakeSquadRepository(CallLog? log = null) : ISquadRepository
{
    public List<Squad> Squads { get; } = [];
    public List<SquadAnswer> Answers { get; } = [];
    public List<SquadInvitation> Invitations { get; } = [];
    public List<SquadReport> Reports { get; } = [];
    public List<Match> Matches { get; } = [];
    public HashSet<Guid> Inactive { get; } = [];
    public bool MatchNear { get; set; }

    public Task LockAsync(IReadOnlyCollection<Guid> squadIds, CancellationToken cancellationToken)
    {
        if (squadIds.Count > 0)
        {
            log?.Record("squads.lock");
        }

        return Task.CompletedTask;
    }

    public Task<Squad?> GetAsync(Guid squadId, CancellationToken cancellationToken) => Task.FromResult(Squads.SingleOrDefault(s => s.Id == squadId));

    public Task<IReadOnlyList<Guid>> ListIdsOfAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([.. Of(userId).Select(s => s.Id)]);

    public Task<(int Memberships, int Captaincies)> CountOfAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult((Of(userId).Count(), Of(userId).Count(s => s.CaptainId == userId)));

    public Task<IReadOnlySet<Guid>> ListActiveMembersAsync(Guid squadId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>>(
            Squads.Single(s => s.Id == squadId).Members.Select(m => m.UserId).Where(id => !Inactive.Contains(id)).ToHashSet());

    public Task<bool> IsBlockedWithAnyAsync(Guid userId, IReadOnlyCollection<Guid> others, CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<IReadOnlyList<Guid>> ListUpcomingMatchIdsAsync(Guid squadId, Guid? onRoster, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(
            [.. Matches.Where(m => m.SquadId == squadId && m.Status == MatchStatus.Open && !m.HasStarted(now)).Select(m => m.Id)]);

    public Task<bool> HasMatchNearAsync(Guid squadId, DateTimeOffset startsAt, TimeSpan gap, Guid? exceptMatchId, CancellationToken cancellationToken) =>
        Task.FromResult(MatchNear);

    public Task<Guid?> GetSquadIdOfMatchAsync(Guid matchId, CancellationToken cancellationToken) =>
        Task.FromResult(Matches.SingleOrDefault(m => m.Id == matchId)?.SquadId);

    public Task<SquadLink?> GetLinkAsync(Guid linkId, CancellationToken cancellationToken) => Task.FromResult<SquadLink?>(null);
    public Task RevokeLinksAsync(Guid squadId, DateTimeOffset now, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<SquadInvitation>> ListInvitationsAsync(Guid squadId, Guid playerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SquadInvitation>>([.. Invitations.Where(i => i.SquadId == squadId && i.PlayerId == playerId)]);

    public Task<SquadInvitation?> GetInvitationAsync(Guid invitationId, CancellationToken cancellationToken) =>
        Task.FromResult(Invitations.SingleOrDefault(i => i.Id == invitationId));

    public Task DeleteEndedInvitationsAsync(Guid squadId, Guid playerId, DateTimeOffset now, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task DeleteOffersAsync(Guid squadId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<SquadApplication>> ListApplicationsAsync(Guid squadId, Guid playerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SquadApplication>>([]);

    public Task<SquadApplication?> GetApplicationAsync(Guid applicationId, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<int> CountPendingApplicationsAsync(Guid playerId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<int> DeleteEndedApplicationsAsync(Guid? squadId, Guid? playerId, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);
    public Task DeleteApplicationsAsync(Guid squadId, Guid playerId, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task<bool> HasPlayedSinceAsync(Guid squadId, Guid playerId, DateTimeOffset since, CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<SquadAnswer?> GetAnswerAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken) =>
        Task.FromResult(Answers.SingleOrDefault(a => a.MatchId == matchId && a.PlayerId == playerId));

    public Task<IReadOnlyList<Guid>> ListComingAsync(Guid matchId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([.. Answers.Where(a => a.MatchId == matchId && a.IsComing).Select(a => a.PlayerId)]);

    public Task DeleteAnswersAsync(Guid userId, IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken)
    {
        Answers.RemoveAll(a => a.PlayerId == userId && matchIds.Contains(a.MatchId));
        return Task.CompletedTask;
    }

    public Task<int> DeleteObsoleteAsync(
        DateTimeOffset answersBefore, DateTimeOffset offersEndedBefore, DateTimeOffset reportsBefore, CancellationToken cancellationToken) =>
        Task.FromResult(0);

    public Task<bool> HasOpenReportAsync(Guid squadId, Guid reporterId, CancellationToken cancellationToken) => Task.FromResult(false);
    public Task<int> CountReportsSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken) => Task.FromResult(0);

    public Task<IReadOnlyList<SquadReport>> ListOpenReportsAsync(Guid squadId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SquadReport>>([.. Reports.Where(r => r.SquadId == squadId && r.ReviewedAt is null)]);

    public void Add(Squad squad) => Squads.Add(squad);
    public void Add(SquadLink link) { }
    public void Add(SquadInvitation invitation) => Invitations.Add(invitation);
    public void Add(SquadAnswer answer) => Answers.Add(answer);
    public void Add(SquadApplication application) => throw new NotSupportedException();
    public void Remove(SquadApplication application) => throw new NotSupportedException();
    public void Add(SquadReport report) => Reports.Add(report);
    public void Remove(SquadInvitation invitation) => Invitations.Remove(invitation);

    private IEnumerable<Squad> Of(Guid userId) => Squads.Where(s => !s.IsClosed && s.MemberOf(userId) is not null);
}

/// <summary>Yalnızca DI doğrulaması için: okuma sorguları gerçek veritabanıyla denenir.</summary>
internal sealed class FakeSquadQueries(SquadApplicationsRow? applications = null) : ISquadQueries
{
    public Task<Guid?> GetLinkSquadIdAsync(Guid linkId, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<Guid?> GetInvitationSquadIdAsync(Guid invitationId, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<(Guid SquadId, Guid PlayerId)?> GetApplicationEndsAsync(Guid applicationId, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyList<SeekingSquadResult>> SearchSeekingAsync(int districtId, Guid viewerId, DateTimeOffset now, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<SquadApplicationsRow> GetApplicationsAsync(Guid squadId, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(applications!);
    public Task<IReadOnlyList<MySquadResult>> ListMineAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyList<MySquadInvitationResult>> ListMyInvitationsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<SquadDetailResult?> GetAsync(Guid squadId, Guid viewerId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<(Guid Id, DateTimeOffset ExpiresAt, int JoinedCount)?> GetActiveLinkAsync(Guid squadId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<SquadLinkRow?> GetLinkAsync(Guid linkId, Guid? viewerId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<SquadRole?> GetRoleAsync(Guid squadId, Guid userId, CancellationToken cancellationToken) => Task.FromResult<SquadRole?>(SquadRole.Captain);
    public Task<SquadRosterResult?> GetRosterAsync(Guid matchId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<HomeResult> GetHomeAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyList<ReportedSquadResult>> ListReportedAsync(DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
}

internal sealed class FakeSquadLinkTokens : ISquadLinkTokens
{
    public string Issue(Guid linkId) => linkId.ToString();
    public bool TryRead(string? token, out Guid linkId) => Guid.TryParse(token, out linkId);
}
