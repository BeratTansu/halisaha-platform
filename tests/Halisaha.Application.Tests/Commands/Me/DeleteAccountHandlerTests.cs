using FluentValidation;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Commands.Me;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Me;

/// <summary>Dilim 17, K6–K10: şekil → profil → parola (dışarıda) → önizleme → transaction: kilit, kurallar, profil, kişi verisi, oturumlar.</summary>
public class DeleteAccountHandlerTests
{
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Emre = Guid.Parse("6b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeUserQueries _users = new();
    private readonly FakeIdentityService _identity;
    private readonly FakeAccountDeletionQueries _deletions;
    private readonly FakeMatchRepository _matches;
    private readonly FakeMatchRequestRepository _requests;
    private readonly FakePlayerProfileRepository _profiles;
    private readonly FakeAccountStore _accounts;
    private readonly FakeRefreshTokenStore _sessions;
    private readonly PlayerProfile _mertsProfile = new(Mert, Position.Forward, 34023);

    public DeleteAccountHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _identity = new FakeIdentityService(_log, _unitOfWork);
        _deletions = new FakeAccountDeletionQueries(_log, _unitOfWork);
        _matches = new FakeMatchRepository(_log, _unitOfWork);
        _requests = new FakeMatchRequestRepository(_log, _unitOfWork);
        _profiles = new FakePlayerProfileRepository(_log, _unitOfWork);
        _accounts = new FakeAccountStore(_log, _unitOfWork);
        _sessions = new FakeRefreshTokenStore(_log, _unitOfWork);
        _profiles.Stored[Mert] = _mertsProfile;
    }

    private readonly FakeSquadRepository _squads = new();

    private DeleteAccountHandler Handler => new(
        new DeleteAccountCommandValidator(), _users, _identity, _deletions, _matches, _requests, _profiles, _accounts, _sessions,
        _unitOfWork, new FixedTimeProvider(Now), new Halisaha.Application.Commands.Squads.SquadDepartures(_squads));

    private static DeleteAccountCommand Valid(string password = "halisaha1") => new(Mert, password);

    private static Match OrganizedBy(Guid organizer) =>
        Match.Create(organizer, venueId: 1, MatchType.Mixed, Now.AddDays(1), 14, 0, null, Now.AddMinutes(-5));

    [Fact]
    public async Task EverythingHappensInOneTransaction_InThisOrder()
    {
        await Handler.HandleAsync(Valid(), CancellationToken.None);

        Assert.Equal(
            ["identity.verify_password (outside transaction)", "deletions.preview (outside transaction)", "uow.begin",
             "profiles.lock (in transaction)", "matches.lock_many (in transaction)", "requests.pending_of_player (in transaction)", "profiles.get (in transaction)",
             "accounts.anonymize (in transaction)", "sessions.end_all (in transaction)", "uow.commit"],
            _log.Calls);
        Assert.True(_mertsProfile.IsDeleted);
        Assert.Equal((Mert, Mert), (_accounts.Anonymized, _sessions.EndedAllFor));
    }

    [Fact]
    public async Task ThePreviewsMatchesAreLocked_AndTheRulesAppliedToTheirCurrentState()
    {
        var mine = OrganizedBy(Mert);
        var emres = OrganizedBy(Emre);
        var joined = Domain.Rules.RequestPolicy.Apply(emres, Mert, [], Now.AddMinutes(-2));
        Domain.Rules.RequestPolicy.Accept(emres, joined, Emre, Now.AddMinutes(-1));
        var third = OrganizedBy(Guid.NewGuid());
        var application = Domain.Rules.RequestPolicy.Apply(third, Mert, [], Now);
        _requests.Stored.Add(application);
        _matches.Many.AddRange([mine, emres, third]);
        _deletions.Preview = new DeletionPreview(
            [new DeletionMatch(mine.Id, mine.StartsAt, "Kartal Arena", 0)],
            [new DeletionMatch(emres.Id, emres.StartsAt, "Yakacık", 1)],
            [new DeletionRequest(application.Id, third.Id, IsApplication: true)],
            PlayedMatches: 4);

        await Handler.HandleAsync(Valid(), CancellationToken.None);

        Assert.Equal(new[] { mine.Id, emres.Id, third.Id }.Order(), Assert.Single(_matches.LockedMany));
        Assert.Equal(MatchStatus.Cancelled, mine.Status);
        Assert.False(emres.IsParticipant(Mert));
        Assert.Equal(RequestStatus.Withdrawn, application.Status);
    }

    [Fact]
    public async Task NoProfile_Is403_BeforeThePasswordIsChecked() // admin; ya da zaten silinmiş
    {
        _users.HasPlayerProfile = false;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("profile.required", exception.Code);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task SuspendedAfterThePasswordCheck_Is403_InsideTheTransaction_AndNothingIsTouched()
    {
        // Parti 2: Mert parolasını yazarken admin onu askıya aldı. Kilitten sonra profil etkin değil.
        Domain.Rules.SuspensionPolicy.Suspend(_mertsProfile, Emre, "Sahte hesap.", [], Now);

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("profile.required", exception.Code);
        Assert.Equal(
            ["identity.verify_password (outside transaction)", "deletions.preview (outside transaction)", "uow.begin",
             "profiles.lock (in transaction)", "uow.rollback"],
            _log.Calls);
        Assert.False(_mertsProfile.IsDeleted);
    }

    [Fact]
    public async Task WrongPassword_Is400_AndNothingIsTouched()
    {
        _identity.PasswordCheck = CredentialVerificationResult.InvalidCredentials;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("auth.wrong_password", exception.Code);
        Assert.Equal(["identity.verify_password (outside transaction)"], _log.Calls);
        Assert.False(_mertsProfile.IsDeleted);
    }

    [Fact]
    public async Task LockedOut_Is429()
    {
        _identity.PasswordCheck = CredentialVerificationResult.LockedOut;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("auth.locked_out", exception.Code);
    }

    [Fact]
    public async Task EmptyPassword_Is400()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() => Handler.HandleAsync(Valid(""), CancellationToken.None));

        Assert.Equal(nameof(DeleteAccountCommand.Password), Assert.Single(exception.Errors).PropertyName);
    }

    [Fact]
    public async Task AMatchStartedSincePreviewing_IsLeftAlone_DeletionStillSucceeds()
    {
        // Önizlemede açıktı; kilitlendiğinde başlamış (saat ilerledi). Kural güncel hâle bakar: maça dokunmaz.
        var mine = Match.Create(Mert, venueId: 1, MatchType.Mixed, Now.AddMinutes(-1), 14, 0, null, Now.AddHours(-2));
        _matches.Many.Add(mine);
        _deletions.Preview = new DeletionPreview([new DeletionMatch(mine.Id, mine.StartsAt, "Kartal Arena", 0)], [], [], 0);

        await Handler.HandleAsync(Valid(), CancellationToken.None);

        Assert.Equal(MatchStatus.Open, mine.Status);
        Assert.True(_mertsProfile.IsDeleted);
    }

    [Fact]
    public void Command_ToString_HidesThePassword() =>
        Assert.DoesNotContain("halisaha1", Valid().ToString());
}
