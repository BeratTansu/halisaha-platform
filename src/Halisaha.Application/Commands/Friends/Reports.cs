using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Friends;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Friends;

/// <param name="MessageText">Dilim 32: bir mesajdan bildirildiyse metni (sunucu okur, istemci göndermez).</param>
public sealed record ReportPlayerCommand(Guid ActorId, Guid PlayerId, ReportReason Reason, string? Note, string? MessageText = null)
{
    // Not ve mesaj kişisel veri: ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, PlayerId = {PlayerId}, Reason = {Reason}");
        return true;
    }
}

/// <summary>
/// Bildir = sebep + not + engel (A8, V4 B'nin ikinci adımı). Sıra: kendin (400 <c>report.self</c>) → çift kilidi (profilin yoksa 403,
/// karşı taraf yoksa 404) → ReportPolicy (sebep ve not 400, tanımıyorsan 403, açık bildirimin 409, günde 10 429) → engelin
/// adımları → bildirim yazılır. Bildirilene hiçbir şey söylenmez.
/// </summary>
public sealed class ReportPlayerHandler(
    IFriendRepository friends, IMatchRepository matches, IReportStore reports, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task HandleAsync(ReportPlayerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.PlayerId == command.ActorId)
        {
            throw Domain.Common.DomainException.Validation("report.self", "You cannot report yourself.");
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await FriendLocks.LockPairAsync(friends, command.ActorId, command.PlayerId, PlayerErrors.NotFound, ct);
            var now = timeProvider.GetUtcNow();

            // Önce kural (takipsiz sorgular), sonra engelin adımları: bildirim reddedilirse engel de yazılmaz.
            var report = ReportPolicy.Create(
                command.ActorId, command.PlayerId, command.Reason, command.Note,
                await reports.AreAcquaintedAsync(command.ActorId, command.PlayerId, now - ReportPolicy.SharedMatchWindow, ct),
                await reports.HasOpenReportAsync(command.ActorId, command.PlayerId, ct),
                await reports.CountSinceAsync(command.ActorId, now.AddDays(-1), ct),
                now,
                command.MessageText);

            await BlockSteps.RunAsync(friends, matches, command.ActorId, command.PlayerId, now, ct);
            reports.Add(report);
        }, cancellationToken);
    }
}

/// <summary>Kadrodan bildir (Dilim 26 Parti 2, D6): kişi Id'siyle değil, bu maçtaki katılımıyla.</summary>
public sealed record ReportParticipantCommand(Guid ActorId, Guid MatchId, Guid ParticipationId, ReportReason Reason, string? Note);

/// <summary>
/// Sıra: katılımın oyuncusu (bu maçta yoksa ya da sen kadroda değilsen 404 <c>participant.not_found</c>) → sonra bildirmenin bütün
/// kuralları (<see cref="ReportPlayerHandler"/>: kendin 400, son 30 günde aynı maçta değilse 403, açık bildirim 409, günde 10 429) ve
/// engel. Maç 30 günden eskiyse B6 tutmaz: 403.
/// </summary>
public sealed class ReportParticipantHandler(IMatchQueries matches, ReportPlayerHandler reports)
{
    public async Task HandleAsync(ReportParticipantCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var mate = await matches.FindRosterMateAsync(command.MatchId, command.ParticipationId, command.ActorId, cancellationToken)
            ?? throw RosterErrors.ParticipantNotFound();
        await reports.HandleAsync(new ReportPlayerCommand(command.ActorId, mate.PlayerId, command.Reason, command.Note), cancellationToken);
    }
}

public sealed record ReviewReportCommand(Guid AdminId, Guid ReportId);

/// <summary>Admin bildirime baktı (B7). Yoksa 404 <c>report.not_found</c>; tekrar çağrılabilir.</summary>
public sealed class ReviewReportHandler(IReportStore reports, IAdminActionLog actions, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(ReviewReportCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var report = await reports.GetAsync(command.ReportId, ct)
                ?? throw Domain.Common.DomainException.NotFound("report.not_found", "No report was found.");
            if (report.ReviewedAt is not null)
            {
                return; // ilk inceleme kalır, ikinci kez kaydedilmez
            }

            var now = timeProvider.GetUtcNow();
            report.MarkReviewed(command.AdminId, now);
            actions.Add(AdminAction.OnMember(command.AdminId, AdminActionType.ReportReviewed, report.ReportedId, now));
        }, cancellationToken);
    }
}

/// <summary>
/// Arkadaşlık verisinin saklama temizliği (KVKK envanteri, Dilim 26): 180 günden eski bildirimler; bekleme süresi bitmiş istekler
/// (ret 30 gün sonra, cevapsız istek 90 + 30 gün sonra); bittikten 30 gün geçmiş bağlantılar. Bildirim temizliğiyle aynı turda.
/// Parti 2: kaldırılalı bir yılı geçen askı kayıtları önce silinir; askı kaydı yaşayan bildirim 180 günü geçse de kalır.
/// </summary>
public sealed class CleanUpFriendDataHandler(
    IFriendRepository friends, IReportStore reports, ISuspensionStore suspensions, TimeProvider timeProvider)
{
    public static readonly TimeSpan EndedLinkKeptFor = TimeSpan.FromDays(30);

    /// <returns>Silinen satır sayısı.</returns>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var deleted = await friends.DeleteObsoleteAsync(
            rejectedBefore: now - FriendshipPolicy.Cooldown,
            pendingCreatedBefore: now - FriendshipPolicy.RequestLifetime - FriendshipPolicy.Cooldown,
            linkEndedBefore: now - EndedLinkKeptFor,
            cancellationToken);
        deleted += await suspensions.DeleteLiftedBeforeAsync(now - SuspensionPolicy.RetentionAfterLift, cancellationToken);
        return deleted + await reports.DeleteOlderThanAsync(now - ReportPolicy.Retention, cancellationToken);
    }
}
