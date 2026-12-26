using FluentValidation;
using Halisaha.Application.Commands.CreateAdmin;
using Halisaha.Application.Commands.Login;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Commands.Register;
using Halisaha.Application.Commands.Requests;
using Halisaha.Application.Commands.Venues;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Queries.Requests;
using Halisaha.Application.Queries.Venues;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Use case'leri ve validator'larını kaydeder. Kayıtlar elle yazılır (assembly taraması yok): kaç use case
    /// olduğu tek bakışta görünür ve FluentValidation'ın DI paketine gerek kalmaz.
    /// Port'ların uygulamaları (Infrastructure) ve TimeProvider (composition root) burada değil.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Scoped: handler scoped port'lara (UoW, repository) bağımlı. Validator durumsuz, ama ileride bir
        // scoped servis isterse yakalanma (captive dependency) olmasın diye o da scoped.
        services.AddScoped<IValidator<RegisterCommand>, RegisterCommandValidator>();
        services.AddScoped<RegisterHandler>();

        services.AddScoped<IValidator<LoginCommand>, LoginCommandValidator>();
        services.AddScoped<LoginHandler>();

        services.AddScoped<Commands.Refresh.RefreshSessionHandler>();
        services.AddScoped<Commands.Logout.EndSessionHandler>();
        // Dilim 23a: şifremi unuttum.
        services.AddScoped<IValidator<Commands.PasswordReset.RequestPasswordResetCommand>, Commands.PasswordReset.RequestPasswordResetCommandValidator>();
        services.AddScoped<Commands.PasswordReset.RequestPasswordResetHandler>();
        services.AddScoped<IValidator<Commands.PasswordReset.ResetPasswordCommand>, Commands.PasswordReset.ResetPasswordCommandValidator>();
        services.AddScoped<Commands.PasswordReset.ResetPasswordHandler>();

        services.AddScoped<GetMeHandler>();

        services.AddScoped<Queries.Locations.ListProvincesHandler>();
        services.AddScoped<Queries.Locations.ListDistrictsHandler>();

        services.AddScoped<IValidator<CreateAdminCommand>, CreateAdminCommandValidator>();
        services.AddScoped<CreateAdminHandler>();

        // Sahalar (Dilim 6).
        services.AddScoped<IValidator<CreateVenueCommand>, CreateVenueCommandValidator>();
        services.AddScoped<CreateVenueHandler>();
        services.AddScoped<IValidator<UpdateVenueCommand>, UpdateVenueCommandValidator>();
        services.AddScoped<UpdateVenueHandler>();
        services.AddScoped<ChangeVenueStatusHandler>();
        services.AddScoped<ListVenuesHandler>();
        services.AddScoped<GetVenueHandler>();
        services.AddScoped<GetMatchHandler>();
        services.AddScoped<GetRosterHandler>();
        // Takım dengeleme önizlemesi (Dilim 18).
        services.AddScoped<IValidator<PreviewTeamBalanceQuery>, PreviewTeamBalanceQueryValidator>();
        services.AddScoped<PreviewTeamBalanceHandler>();
        // Genetik algoritmayla dengeleme ve taslağın puanı (Dilim 25).
        services.AddScoped<TeamBalanceInputs>();
        services.AddScoped<ScoreTeamBalanceHandler>();
        // Telefon (Dilim 14, G2).
        services.AddScoped<IValidator<Commands.Me.UpdatePhoneCommand>, Commands.Me.UpdatePhoneCommandValidator>();
        services.AddScoped<Commands.Me.UpdatePhoneHandler>();
        services.AddScoped<Commands.Me.ChooseJerseyHandler>();
        // Dilim 37: Google'la giriş, kısa kayıtta sorulmayan pozisyon, girişsiz maç sayfası.
        services.AddScoped<Commands.Google.GoogleSignInHandler>();
        services.AddScoped<Commands.Google.LinkGoogleHandler>();
        services.AddScoped<IValidator<Commands.Google.RegisterWithGoogleCommand>, Commands.Google.RegisterWithGoogleCommandValidator>();
        services.AddScoped<Commands.Google.RegisterWithGoogleHandler>();
        services.AddScoped<Commands.Me.ChoosePositionHandler>();
        services.AddScoped<GetPublicMatchHandler>();
        // Dilim 38: maçı düzenleme.
        services.AddScoped<IValidator<EditMatchCommand>, EditMatchCommandValidator>();
        services.AddScoped<EditMatchHandler>();
        // Profil ve hesap (Dilim 17).
        services.AddScoped<IValidator<Commands.Me.UpdateProfileCommand>, Commands.Me.UpdateProfileCommandValidator>();
        services.AddScoped<Commands.Me.UpdateProfileHandler>();
        services.AddScoped<IValidator<Commands.Me.ChangePasswordCommand>, Commands.Me.ChangePasswordCommandValidator>();
        services.AddScoped<Commands.Me.ChangePasswordHandler>();
        services.AddScoped<Queries.Me.GetDeletionPreviewHandler>();
        services.AddScoped<IValidator<Commands.Me.DeleteAccountCommand>, Commands.Me.DeleteAccountCommandValidator>();
        services.AddScoped<Commands.Me.DeleteAccountHandler>();
        // Profil soruları (Dilim 22).
        services.AddScoped<Queries.Me.GetAssessmentHandler>();
        services.AddScoped<IValidator<Commands.Me.SubmitAssessmentCommand>, Commands.Me.SubmitAssessmentCommandValidator>();
        services.AddScoped<Commands.Me.SubmitAssessmentHandler>();
        services.AddScoped<SearchMatchesHandler>();
        services.AddScoped<ApplyToMatchHandler>();
        services.AddScoped<IValidator<InviteToMatchCommand>, InviteToMatchCommandValidator>();
        services.AddScoped<InviteToMatchHandler>();
        services.AddScoped<WithdrawRequestHandler>();
        services.AddScoped<AcceptRequestHandler>();
        services.AddScoped<RejectRequestHandler>();
        services.AddScoped<LeaveMatchHandler>();
        services.AddScoped<CancelMatchHandler>();
        services.AddScoped<UpdateMatchCapacityHandler>();
        services.AddScoped<CompleteMatchHandler>();
        // Haftalık maç ve hatırlatma (Dilim 35); son ikisini arka plan işi çağırır.
        services.AddScoped<SetWeeklyHandler>();
        services.AddScoped<OpenWeeklyMatchesHandler>();
        services.AddScoped<SendMatchRemindersHandler>();
        services.AddScoped<IValidator<RecordAttendanceCommand>, RecordAttendanceCommandValidator>();
        services.AddScoped<RecordAttendanceHandler>();
        services.AddScoped<GetAttendanceHandler>();

        // Sohbet (Dilim 32).
        services.AddScoped<Commands.Chat.ChatAnnouncer>();
        services.AddScoped<Commands.Chat.SendMatchMessageHandler>();
        services.AddScoped<Commands.Chat.SendDirectMessageHandler>();
        services.AddScoped<Commands.Chat.MarkMatchChatReadHandler>();
        services.AddScoped<Commands.Chat.MarkDirectChatReadHandler>();
        services.AddScoped<Commands.Chat.MarkMessagesDeliveredHandler>();
        services.AddScoped<Commands.Chat.DeleteMessageHandler>();
        services.AddScoped<Commands.Chat.ReportMessageHandler>();
        services.AddScoped<Commands.Chat.BlockMessageSenderHandler>();
        services.AddScoped<Commands.Chat.CleanUpChatHandler>();
        services.AddScoped<Queries.Chat.GetMatchChatHandler>();
        services.AddScoped<Queries.Chat.GetDirectChatHandler>();
        services.AddScoped<Queries.Chat.ListConversationsHandler>();
        services.AddScoped<Queries.Chat.CountUnreadMessagesHandler>();

        // Skor, gol, asist (Dilim 30).
        services.AddScoped<Commands.Stats.EnterScoreHandler>();
        services.AddScoped<Commands.Stats.DeclareStatsHandler>();
        services.AddScoped<Commands.Stats.ApproveStatsHandler>();
        services.AddScoped<Queries.Stats.GetMatchStatsHandler>();
        services.AddScoped<Queries.Stats.GetMyStatsHandler>();
        services.AddScoped<Queries.Stats.RankFriendsHandler>();
        services.AddScoped<IValidator<Halisaha.Application.Commands.Ratings.RatePlayerCommand>, Halisaha.Application.Commands.Ratings.RatePlayerCommandValidator>();
        services.AddScoped<Halisaha.Application.Commands.Ratings.RatePlayerHandler>();
        services.AddScoped<IValidator<Commands.Mvp.VoteMvpCommand>, Commands.Mvp.VoteMvpCommandValidator>();
        services.AddScoped<Commands.Mvp.VoteMvpHandler>();
        services.AddScoped<Commands.Mvp.RevealDueMvpsHandler>();
        services.AddScoped<GetRatingSheetHandler>();
        services.AddScoped<Halisaha.Application.Queries.Players.ListTeammatesHandler>();
        services.AddScoped<Halisaha.Application.Queries.Suggestions.SuggestMatchesHandler>();
        services.AddScoped<Halisaha.Application.Queries.Suggestions.SuggestInvitationsHandler>();
        services.AddScoped<Halisaha.Application.Queries.Players.FindPlayerByCodeHandler>();
        services.AddScoped<ListPendingApplicationsHandler>();
        services.AddScoped<ListMyInvitationsHandler>();
        services.AddScoped<ListMyApplicationsHandler>();
        services.AddScoped<ListMyMatchesHandler>();
        services.AddScoped<IValidator<ListMyMatchesQuery>, ListMyMatchesQueryValidator>();

        // Maçlar (Dilim 7).
        services.AddScoped<IValidator<CreateMatchCommand>, CreateMatchCommandValidator>();
        services.AddScoped<IValidator<SearchMatchesQuery>, SearchMatchesQueryValidator>();
        services.AddScoped<IValidator<UpdateMatchCapacityCommand>, UpdateMatchCapacityCommandValidator>();
        services.AddScoped<CreateMatchHandler>();

        // İlan çözümleme (Dilim 19): yazmaz. Model (IListingParser) ve günlük tavan Infrastructure'da.
        services.AddScoped<IValidator<Queries.Listings.ParseListingQuery>, Queries.Listings.ParseListingQueryValidator>();
        services.AddScoped<Queries.Listings.ParseListingHandler>();

        // Kadro düzeni (Dilim 16).
        services.AddScoped<IValidator<ArrangeLineupCommand>, ArrangeLineupCommandValidator>();
        services.AddScoped<ArrangeLineupHandler>();
        services.AddScoped<ResetLineupHandler>();
        services.AddScoped<ConfirmPlayedLineupHandler>();
        services.AddScoped<RemoveFromRosterHandler>();

        // Bildirimler (Dilim 21): yazma yok; bildirimi onu doğuran değişiklik yazar.
        services.AddScoped<Queries.Notifications.ListNotificationsHandler>();
        services.AddScoped<Queries.Notifications.CountUnreadNotificationsHandler>();
        services.AddScoped<Commands.Notifications.MarkNotificationsReadHandler>();
        services.AddScoped<Commands.Notifications.CleanUpNotificationsHandler>();
        services.AddScoped<Commands.Phones.RegisterPhoneHandler>();
        services.AddScoped<Commands.Phones.ReadPhoneAlertsHandler>();

        // Arkadaşlar (Dilim 26).
        services.AddScoped<Queries.Friends.ListFriendsHandler>();
        services.AddScoped<Queries.Friends.ListFriendRequestsHandler>();
        services.AddScoped<Commands.Friends.SendFriendRequestHandler>();
        services.AddScoped<Commands.Friends.RespondToFriendRequestHandler>();
        services.AddScoped<Commands.Friends.WithdrawFriendRequestHandler>();
        services.AddScoped<Commands.Friends.RemoveFriendHandler>();
        services.AddScoped<Queries.Friends.GetMyFriendLinkHandler>();
        services.AddScoped<Queries.Friends.PreviewFriendLinkHandler>();
        services.AddScoped<Commands.Friends.CreateFriendLinkHandler>();
        services.AddScoped<Commands.Friends.RevokeFriendLinkHandler>();
        services.AddScoped<Commands.Friends.AcceptFriendLinkHandler>();
        services.AddScoped<Queries.Friends.GetFriendProfileHandler>();
        services.AddScoped<Queries.Friends.ListBlocksHandler>();
        services.AddScoped<Commands.Friends.BlockPlayerHandler>();
        services.AddScoped<Commands.Friends.UnblockPlayerHandler>();
        services.AddScoped<Commands.Friends.ReportPlayerHandler>();
        services.AddScoped<Commands.Friends.ReportParticipantHandler>();
        services.AddScoped<Commands.Friends.SendFriendRequestToParticipantHandler>();
        services.AddScoped<Commands.Friends.BlockParticipantHandler>();
        services.AddScoped<Commands.Admin.GetSuspensionPreviewHandler>();
        services.AddScoped<Commands.Admin.SuspendUserHandler>();
        services.AddScoped<Commands.Admin.LiftSuspensionHandler>();
        services.AddScoped<Queries.Admin.ListSuspensionsHandler>();
        // Yönetici paneli (Dilim 36a).
        services.AddScoped<Queries.Admin.GetAdminOverviewHandler>();
        services.AddScoped<Queries.Admin.CountOpenReportsHandler>();
        services.AddScoped<IValidator<Queries.Admin.ListAdminVenuesQuery>, Queries.Admin.ListAdminVenuesQueryValidator>();
        services.AddScoped<Queries.Admin.ListAdminVenuesHandler>();
        services.AddScoped<Queries.Admin.GetAdminVenueHandler>();
        // Dilim 36b: üyeler, maçlar, işlem kaydı.
        services.AddScoped<IValidator<Queries.Admin.ListAdminMembersQuery>, Queries.Admin.ListAdminMembersQueryValidator>();
        services.AddScoped<Queries.Admin.ListAdminMembersHandler>();
        services.AddScoped<Queries.Admin.GetAdminMemberHandler>();
        services.AddScoped<IValidator<Queries.Admin.ListAdminMatchesQuery>, Queries.Admin.ListAdminMatchesQueryValidator>();
        services.AddScoped<Queries.Admin.ListAdminMatchesHandler>();
        services.AddScoped<Queries.Admin.GetAdminMatchHandler>();
        services.AddScoped<IValidator<Queries.Admin.ListAdminActionsQuery>, Queries.Admin.ListAdminActionsQueryValidator>();
        services.AddScoped<Queries.Admin.ListAdminActionsHandler>();
        // Dilim 36c: saha önerileri.
        services.AddScoped<SuggestVenueHandler>();
        services.AddScoped<DeclineVenueSuggestionHandler>();
        services.AddScoped<ListMyVenueSuggestionsHandler>();
        services.AddScoped<ListVenueSuggestionsHandler>();
        services.AddScoped<GetVenueSuggestionHandler>();
        services.AddScoped<CleanUpAdminDataHandler>();
        services.AddScoped<Commands.Friends.ReviewReportHandler>();
        services.AddScoped<Commands.Friends.CleanUpFriendDataHandler>();
        services.AddScoped<Commands.Availability.CleanUpAvailabilityHandler>();
        services.AddScoped<IValidator<Commands.Availability.SetAvailabilityCommand>, Commands.Availability.SetAvailabilityCommandValidator>();
        services.AddScoped<Commands.Availability.SetAvailabilityHandler>();
        services.AddScoped<Commands.Availability.ExtendAvailabilityHandler>();
        services.AddScoped<Commands.Availability.ClearAvailabilityHandler>();
        services.AddScoped<Queries.Availability.GetMyAvailabilityHandler>();
        services.AddScoped<Queries.Suggestions.SuggestPoolHandler>();
        services.AddScoped<Queries.Friends.ListReportsHandler>();
        services.AddScoped<Queries.Friends.CountOpenFriendRequestsHandler>();

        // Kalıcı takım (Karar 42).
        services.AddScoped<Commands.Squads.SquadSteps>();
        services.AddScoped<Commands.Squads.SquadDepartures>();
        services.AddScoped<Commands.Opponents.OfferSteps>();
        services.AddScoped<Commands.Opponents.GameSteps>();
        services.AddScoped<Commands.Opponents.PostSquadAdHandler>();
        services.AddScoped<Commands.Opponents.CloseSquadAdHandler>();
        services.AddScoped<Commands.Opponents.RenewOfferCodeHandler>();
        services.AddScoped<Commands.Opponents.SendOfferHandler>();
        services.AddScoped<Commands.Opponents.RejectOfferHandler>();
        services.AddScoped<Commands.Opponents.WithdrawOfferHandler>();
        services.AddScoped<Commands.Opponents.CounterOfferHandler>();
        services.AddScoped<Commands.Opponents.AcceptOfferHandler>();
        services.AddScoped<Commands.Opponents.SeekOpponentHandler>();
        services.AddScoped<Commands.Opponents.ConfirmVenueHandler>();
        services.AddScoped<Commands.Opponents.ProposeChangeHandler>();
        services.AddScoped<Commands.Opponents.AnswerChangeHandler>();
        services.AddScoped<Commands.Opponents.ApproveScoreHandler>();
        services.AddScoped<Commands.Opponents.SendBookingRemindersHandler>();
        services.AddScoped<Commands.Opponents.AcceptSilentScoresHandler>();
        services.AddScoped<Commands.Opponents.CleanUpOpponentDataHandler>();
        services.AddScoped<Queries.Opponents.SearchOpponentsHandler>();
        services.AddScoped<Queries.Opponents.GetSquadBoardHandler>();
        services.AddScoped<Queries.Opponents.GetOfferTargetHandler>();
        services.AddScoped<Queries.Opponents.GetPairingHandler>();
        services.AddScoped<Commands.Squads.CreateSquadHandler>();
        services.AddScoped<Commands.Squads.EditSquadHandler>();
        services.AddScoped<Commands.Squads.CloseSquadHandler>();
        services.AddScoped<Commands.Squads.LeaveSquadHandler>();
        services.AddScoped<Commands.Squads.RemoveSquadMemberHandler>();
        services.AddScoped<Commands.Squads.SetDeputyHandler>();
        services.AddScoped<Commands.Squads.TransferCaptaincyHandler>();
        services.AddScoped<Commands.Squads.CreateSquadLinkHandler>();
        services.AddScoped<Commands.Squads.RevokeSquadLinkHandler>();
        services.AddScoped<Commands.Squads.JoinSquadByLinkHandler>();
        services.AddScoped<Commands.Squads.InviteToSquadHandler>();
        services.AddScoped<Commands.Squads.WithdrawSquadInvitationHandler>();
        services.AddScoped<Commands.Squads.AnswerSquadInvitationHandler>();
        services.AddScoped<IValidator<Commands.Squads.AnswerSquadMatchCommand>, Commands.Squads.AnswerSquadMatchCommandValidator>();
        services.AddScoped<Commands.Squads.AnswerSquadMatchHandler>();
        services.AddScoped<IValidator<Commands.Squads.AnnounceSquadRosterCommand>, Commands.Squads.AnnounceSquadRosterCommandValidator>();
        services.AddScoped<Commands.Squads.AnnounceSquadRosterHandler>();
        services.AddScoped<Commands.Squads.HandOverMatchHandler>();
        services.AddScoped<Commands.Squads.SendRosterRemindersHandler>();
        services.AddScoped<Commands.Squads.CleanUpSquadDataHandler>();
        services.AddScoped<Commands.Squads.ReportSquadHandler>();
        services.AddScoped<Commands.Squads.ModerateSquadHandler>();
        services.AddScoped<Commands.Squads.SeekPlayersHandler>();
        services.AddScoped<Commands.Squads.ApplyToSquadHandler>();
        services.AddScoped<Commands.Squads.WithdrawSquadApplicationHandler>();
        services.AddScoped<Commands.Squads.AnswerSquadApplicationHandler>();
        services.AddScoped<Queries.Squads.SearchSquadsHandler>();
        services.AddScoped<Queries.Squads.GetSquadApplicationsHandler>();
        services.AddScoped<Queries.Squads.ListMySquadsHandler>();
        services.AddScoped<Queries.Squads.GetSquadHandler>();
        services.AddScoped<Queries.Squads.GetSquadLinkHandler>();
        services.AddScoped<Queries.Squads.PreviewSquadLinkHandler>();
        services.AddScoped<Queries.Squads.GetSquadRosterHandler>();
        services.AddScoped<Queries.Squads.ListReportedSquadsHandler>();
        services.AddScoped<Queries.Me.GetHomeHandler>();

        return services;
    }
}
