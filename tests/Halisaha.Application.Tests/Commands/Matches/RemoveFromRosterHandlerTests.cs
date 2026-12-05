using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Matches;

/// <summary>Dilim 16: kadrodan çıkarma; kilit → geçmiş → kabul edilmiş isteği izlenerek yükle → domain → commit.</summary>
public sealed class RemoveFromRosterHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ahmet = Guid.Parse("c0000000-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("c0000000-0000-4000-8000-000000000002");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly FakeMatchRequestRepository _requests;
    private readonly Match _match = Match.Create(Ahmet, 7, MatchType.Mixed, Now.AddDays(2), 14, 0, null, Now.AddDays(-1));
    private readonly MatchRequest _accepted;

    public RemoveFromRosterHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork) { Stored = _match };
        _requests = new FakeMatchRequestRepository(_log, _unitOfWork);
        _accepted = RequestPolicy.Apply(_match, Mert, [], Now.AddHours(-2));
        RequestPolicy.Accept(_match, _accepted, Ahmet, Now.AddHours(-1));
        _requests.Stored.Add(_accepted);
    }

    [Fact]
    public async Task Removes_AndMarksTheAcceptedRequest_InsideTheLock()
    {
        await Handler().HandleAsync(new RemoveFromRosterCommand(Ahmet, _match.Id, Mert), CancellationToken.None);

        Assert.False(_match.IsParticipant(Mert));
        Assert.Equal(RequestStatus.Removed, _accepted.Status);
        Assert.Equal(
            ["uow.begin", "matches.lock (in transaction)", "requests.history (in transaction)", "requests.get (in transaction)", "uow.commit"],
            _log.Calls);
    }

    [Fact]
    public async Task UnknownMatch_Is404_NothingChanges()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Handler().HandleAsync(new RemoveFromRosterCommand(Ahmet, Guid.NewGuid(), Mert), CancellationToken.None));

        Assert.Equal("match.not_found", exception.Code);
        Assert.Equal(RequestStatus.Accepted, _accepted.Status);
    }

    private RemoveFromRosterHandler Handler() => new(_matches, _requests, _unitOfWork, new FixedTimeProvider(Now));
}
