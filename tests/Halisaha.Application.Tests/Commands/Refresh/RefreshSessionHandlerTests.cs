using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Authorization;
using Halisaha.Application.Commands.Refresh;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;

namespace Halisaha.Application.Tests.Commands.Refresh;

/// <summary>
/// Yenilemenin akışı sahte port'larla (Dilim 11). Asıl iddia sıra: kural transaction içinde, red de commit edilir
/// (tekrar kullanımda iptal kalıcı olsun), 401 commit'ten sonra. Kilit ve kurallar Infrastructure testlerinde.
/// </summary>
public sealed class RefreshSessionHandlerTests
{
    private static readonly Guid Ahmet = Guid.Parse("3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e");
    private static readonly IssuedRefreshToken Next = new("next-token", new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeRefreshTokenStore _sessions;
    private readonly FakeIdentityService _identity;
    private readonly FakeTokenService _tokens;
    private readonly ListLogger<RefreshSessionHandler> _logger = new();
    private readonly FakeUserQueries _users = new();
    private readonly RefreshSessionHandler _handler;

    public RefreshSessionHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _sessions = new FakeRefreshTokenStore(_log, _unitOfWork);
        _identity = new FakeIdentityService(_log, _unitOfWork);
        _tokens = new FakeTokenService(_log);
        _users.Log = _log;
        _handler = new RefreshSessionHandler(_unitOfWork, _sessions, _identity, _users, _tokens, _logger);
    }

    [Fact]
    public async Task ASuspendedAccount_GetsTheUsual401_AndNoAccessToken()
    {
        // Parti 2: askı oturumları kapatır; bu kontrol yalnızca aynı anda gelen bir yenilemeyi yakalar.
        _sessions.Rotation = RefreshTokenRotation.Rotated(Ahmet, Next);
        _users.Suspended.Add(Ahmet);

        var exception = await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(new RefreshSessionCommand("old-token"), CancellationToken.None));

        Assert.Equal((DomainErrorKind.Unauthenticated, "auth.refresh_invalid"), (exception.Kind, exception.Code));
        Assert.DoesNotContain("tokens.create", _log.Calls);
    }

    [Fact]
    public async Task ValidToken_RotatesInATransaction_ThenReadsCurrentRoles_ThenCreatesTheAccessToken()
    {
        _sessions.Rotation = RefreshTokenRotation.Rotated(Ahmet, Next);

        var result = await _handler.HandleAsync(new RefreshSessionCommand("old-token"), CancellationToken.None);

        Assert.Equal(
        [
            "uow.begin",
            "sessions.rotate (in transaction)",
            "uow.commit",
            "identity.get_roles (outside transaction)",
            "users.is_suspended",
            "tokens.create",
        ], _log.Calls);
        Assert.Equal("old-token", _sessions.Rotated);
        Assert.Equal(Ahmet, result.UserId);
        Assert.Equal(Ahmet, _identity.RolesReadFor);
        Assert.Same(Next, result.RefreshToken);
        Assert.Equal($"token-for-{Ahmet}", result.AccessToken.Value);
    }

    [Fact]
    public async Task RolesComeFromTheDatabase_NotFromTheOldToken()
    {
        // Ahmet login olduğunda admin değildi; sonra admin yapıldı. Yeni access token bunu taşır (tersi de aynı yol).
        _sessions.Rotation = RefreshTokenRotation.Rotated(Ahmet, Next);
        _identity.CurrentRoles = [Roles.Admin];

        await _handler.HandleAsync(new RefreshSessionCommand("old-token"), CancellationToken.None);

        Assert.Equal([Roles.Admin], _tokens.ReceivedRoles);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task NoToken_Is401_WithoutTouchingTheDatabase(string? token)
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            _handler.HandleAsync(new RefreshSessionCommand(token), CancellationToken.None));

        Assert.Equal("auth.refresh_invalid", exception.Code);
        Assert.Equal(DomainErrorKind.Unauthenticated, exception.Kind);
        Assert.Empty(_log.Calls);
    }

    [Theory]
    [InlineData(RefreshTokenRotationStatus.Unknown)]
    [InlineData(RefreshTokenRotationStatus.Expired)]
    [InlineData(RefreshTokenRotationStatus.Revoked)]
    [InlineData(RefreshTokenRotationStatus.Reused)]
    public async Task RejectedToken_IsTheSame401_AfterTheTransactionCommits(RefreshTokenRotationStatus status)
    {
        _sessions.Rotation = RefreshTokenRotation.Rejected(status);

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            _handler.HandleAsync(new RefreshSessionCommand("old-token"), CancellationToken.None));

        Assert.Equal("auth.refresh_invalid", exception.Code);
        // Commit edildi, rollback yok: tekrar kullanımda ailenin iptali kalıcı olur.
        Assert.Equal(["uow.begin", "sessions.rotate (in transaction)", "uow.commit"], _log.Calls);
        Assert.Null(_tokens.ReceivedUserId);
    }

    [Fact]
    public async Task Reuse_IsLoggedAsAWarning_OtherRejectionsAreNot()
    {
        _sessions.Rotation = RefreshTokenRotation.Rejected(RefreshTokenRotationStatus.Unknown);
        await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(new RefreshSessionCommand("x"), CancellationToken.None));
        Assert.Empty(_logger.Messages);

        _sessions.Rotation = RefreshTokenRotation.Rejected(RefreshTokenRotationStatus.Reused);
        await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(new RefreshSessionCommand("x"), CancellationToken.None));
        var message = Assert.Single(_logger.Messages);
        Assert.DoesNotContain("x", message.Split(' '), StringComparer.Ordinal); // token değeri log'a girmez
    }

    [Fact]
    public async Task UserNoLongerExists_Is401_AndNoAccessTokenIsCreated()
    {
        _sessions.Rotation = RefreshTokenRotation.Rotated(Ahmet, Next);
        _identity.CurrentRoles = null;

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            _handler.HandleAsync(new RefreshSessionCommand("old-token"), CancellationToken.None));

        Assert.Equal("auth.refresh_invalid", exception.Code);
        Assert.Null(_tokens.ReceivedUserId);
    }

    [Fact]
    public void Command_DoesNotPrintTheToken()
    {
        Assert.DoesNotContain("gizli", new RefreshSessionCommand("gizli").ToString(), StringComparison.Ordinal);
    }
}
