using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.CreateAdmin;
using Halisaha.Application.Commands.Login;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Commands.Register;
using Halisaha.Application.Commands.Venues;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Venues;
using Halisaha.Application.Tests.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Halisaha.Application.Tests;

public class DependencyInjectionTests
{
    [Fact]
    public void AddApplication_RegistersRegisterHandlerWithItsValidator()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<RegisterHandler>());
    }

    [Fact]
    public void AddApplication_RegistersLoginHandlerWithItsValidator()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<LoginHandler>());
    }

    [Fact]
    public void AddApplication_RegistersThePasswordResetUseCases()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.PasswordReset.RequestPasswordResetHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.PasswordReset.ResetPasswordHandler>());
    }

    [Fact]
    public void AddApplication_RegistersGetMeHandler()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<GetMeHandler>());
    }

    [Fact]
    public void AddApplication_RegistersTheNotificationHandlers()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Notifications.ListNotificationsHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Notifications.CountUnreadNotificationsHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Notifications.MarkNotificationsReadHandler>());
    }

    [Fact]
    public void AddApplication_RegistersUpdatePhoneHandlerWithItsValidator()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Me.UpdatePhoneHandler>());
    }

    [Fact]
    public void AddApplication_RegistersUpdateProfileHandlerWithItsValidator()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Me.UpdateProfileHandler>());
    }

    [Fact]
    public void AddApplication_RegistersChangePasswordHandlerWithItsValidator()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Me.ChangePasswordHandler>());
    }

    [Fact]
    public void AddApplication_RegistersTheAccountDeletionUseCases()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Me.DeleteAccountHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Me.GetDeletionPreviewHandler>());
    }

    [Fact]
    public void AddApplication_RegistersCreateAdminHandlerWithItsValidator()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<CreateAdminHandler>());
    }

    [Fact]
    public void AddApplication_RegistersTheVenueUseCases()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<CreateVenueHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<UpdateVenueHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ChangeVenueStatusHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ListVenuesHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<GetVenueHandler>());
    }

    [Fact]
    public void AddApplication_RegistersCreateMatchHandlerWithItsValidator()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<CreateMatchHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Matches.GetMatchHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Matches.SearchMatchesHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Requests.ApplyToMatchHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Requests.InviteToMatchHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Requests.WithdrawRequestHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Requests.AcceptRequestHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Requests.RejectRequestHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<LeaveMatchHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<CancelMatchHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<CompleteMatchHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<RecordAttendanceHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Ratings.RatePlayerHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Matches.GetRatingSheetHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Players.ListTeammatesHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Players.FindPlayerByCodeHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Matches.GetAttendanceHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<UpdateMatchCapacityHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ArrangeLineupHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ConfirmPlayedLineupHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Mvp.VoteMvpHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Mvp.RevealDueMvpsHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ResetLineupHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<RemoveFromRosterHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Requests.ListPendingApplicationsHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Requests.ListMyInvitationsHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Requests.ListMyApplicationsHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Me.ListMyMatchesHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Listings.ParseListingHandler>());
    }

    [Fact]
    public void AddApplication_RegistersTheFriendUseCases()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Friends.ListFriendsHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Friends.ListFriendRequestsHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.SendFriendRequestHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.RespondToFriendRequestHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.WithdrawFriendRequestHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.RemoveFriendHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Friends.GetMyFriendLinkHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Friends.PreviewFriendLinkHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.CreateFriendLinkHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.RevokeFriendLinkHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.AcceptFriendLinkHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.BlockPlayerHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.ReportPlayerHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.ReviewReportHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.CleanUpFriendDataHandler>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Halisaha.Application.Queries.Friends.ListReportsHandler>());
    }

    private static ServiceProvider BuildProvider()
    {
        // Port'lar Infrastructure'ın, TimeProvider composition root'un işi; burada sahteleriyle doldurulur.
        var services = new ServiceCollection();
        services.AddApplication();
        services.AddSingleton<CallLog>();
        services.AddScoped<FakeUnitOfWork>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<FakeUnitOfWork>());
        services.AddScoped<IIdentityService, FakeIdentityService>();
        services.AddScoped<IPlayerProfileRepository, FakePlayerProfileRepository>();
        services.AddScoped<ILocationQueries, FakeLocationQueries>();
        services.AddScoped<IUserQueries, FakeUserQueries>();
        services.AddSingleton<ITokenService, FakeTokenService>();
        services.AddScoped<IRefreshTokenStore, FakeRefreshTokenStore>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IVenueRepository, FakeVenueRepository>();
        services.AddScoped<IVenueQueries, FakeVenueQueries>();
        services.AddScoped<IAdminQueries, FakeAdminQueries>();
        services.AddScoped<IAdminActionLog, FakeAdminActionLog>();
        services.AddScoped<IVenueSuggestionStore, FakeVenueSuggestionStore>();
        services.AddScoped<IMatchRepository, FakeMatchRepository>();
        services.AddScoped<IMatchRequestRepository, FakeMatchRequestRepository>();
        services.AddScoped<IMatchRequestQueries, FakeMatchRequestQueries>();
        services.AddScoped<IMatchQueries, FakeMatchQueries>();
        services.AddScoped<IMatchScheduleQueries, FakeMatchScheduleQueries>();
        services.AddScoped<IRatingRepository, FakeRatingRepository>();
        services.AddScoped<IMvpVoteRepository, FakeMvpVoteRepository>();
        services.AddScoped<IPlayerStatsQueries, FakePlayerStatsQueries>();
        services.AddScoped<IStatsQueries, FakeStatsQueries>();
        services.AddScoped<IChatStore, FakeChatStore>();
        services.AddScoped<Halisaha.Application.Abstractions.Phones.IPhoneDevices, FakePhoneDevices>();
        services.AddSingleton<Halisaha.Application.Abstractions.Phones.IPhoneSignals, FakePhoneSignals>();
        services.AddSingleton<Halisaha.Application.Abstractions.Chat.IChatSignals, FakeChatSignals>();
        services.AddScoped<IBalanceProfileQueries, FakeBalanceProfileQueries>();
        services.AddScoped<ITeammateQueries, FakeTeammateQueries>();
        services.AddScoped<ISuggestionQueries, FakeSuggestionQueries>();
        services.AddScoped<IMyMatchQueries, FakeMyMatchQueries>();
        services.AddScoped<IContactSettingsStore, FakeContactSettingsStore>();
        services.AddScoped<IAccountStore, FakeAccountStore>();
        services.AddScoped<IAccountDeletionQueries, FakeAccountDeletionQueries>();
        services.AddScoped<INotificationStore, FakeNotificationStore>();
        services.AddScoped<FakeFriendStore>();
        services.AddScoped<IFriendRepository>(sp => sp.GetRequiredService<FakeFriendStore>());
        services.AddScoped<IFriendQueries>(sp => sp.GetRequiredService<FakeFriendStore>());
        services.AddSingleton<Halisaha.Application.Abstractions.Friends.IFriendLinkTokens, FakeFriendLinkTokens>();
        services.AddScoped<IReportStore, FakeReportStore>();
        services.AddScoped<ISuspensionStore, FakeSuspensionStore>();
        services.AddScoped<IAvailabilityRepository, FakeAvailabilityRepository>();
        services.AddScoped<IPoolQueries, FakePoolQueries>();
        services.AddScoped<ISquadRepository>(_ => new FakeSquadRepository());
        services.AddScoped<ISquadQueries>(_ => new FakeSquadQueries());
        services.AddScoped(_ => Unused.Of<IOpponentRepository>());
        services.AddScoped(_ => Unused.Of<IOpponentQueries>());
        services.AddSingleton<Halisaha.Application.Abstractions.Squads.ISquadLinkTokens, FakeSquadLinkTokens>();
        services.AddScoped<Halisaha.Application.Abstractions.Listings.IListingParser, FakeListingParser>();
        services.AddSingleton<Halisaha.Application.Abstractions.Listings.IListingParseBudget, FakeListingParseBudget>();
        services.AddSingleton<Halisaha.Application.Abstractions.Email.IPasswordResetThrottle, FakePasswordResetThrottle>();
        services.AddSingleton<Halisaha.Application.Abstractions.Email.IPasswordResetMailer, FakePasswordResetMailer>();
        services.AddSingleton<Halisaha.Application.Abstractions.Email.ISuspensionMailer, FakeSuspensionMailer>();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>)); // host'un verdiği loglama

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }
}
