using Halisaha.Application.Commands.Logout;
using Halisaha.Application.Tests.Fakes;

namespace Halisaha.Application.Tests.Commands.Logout;

/// <summary>Çıkışın akışı sahte port'larla (Dilim 11): oturum transaction içinde biter, çerez yoksa hiçbir şey yapılmaz.</summary>
public sealed class EndSessionHandlerTests
{
    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeRefreshTokenStore _sessions;
    private readonly EndSessionHandler _handler;

    public EndSessionHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _sessions = new FakeRefreshTokenStore(_log, _unitOfWork);
        _handler = new EndSessionHandler(_unitOfWork, _sessions);
    }

    [Fact]
    public async Task Token_EndsItsSessionInsideATransaction()
    {
        await _handler.HandleAsync(new EndSessionCommand("ahmets-token"), CancellationToken.None);

        Assert.Equal(["uow.begin", "sessions.end (in transaction)", "uow.commit"], _log.Calls);
        Assert.Equal("ahmets-token", _sessions.Ended);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task NoToken_DoesNothing_AndDoesNotFail(string? token)
    {
        await _handler.HandleAsync(new EndSessionCommand(token), CancellationToken.None);

        Assert.Empty(_log.Calls);
    }

    [Fact]
    public void Command_DoesNotPrintTheToken()
    {
        Assert.DoesNotContain("gizli", new EndSessionCommand("gizli").ToString(), StringComparison.Ordinal);
    }
}
