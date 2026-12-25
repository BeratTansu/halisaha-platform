using Halisaha.Application.Abstractions.Email;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Admin;

/// <summary>Askıya alınırsa ne olur (V1 A'nın alt sayfası): kim, kaç açık bildirim, kaç maç iptal, kaç maçtan çıkar.</summary>
public sealed record SuspensionPreview(Guid UserId, string FullName, int OpenReports, int MatchesToCancel, int MatchesToLeave);

public sealed record GetSuspensionPreviewQuery(Guid UserId);

/// <summary>
/// <c>GET /api/admin/users/{id}/suspension-preview</c>. 404 <c>player.not_found</c> (oyuncu profili yok); 409 <c>profile.deleted</c>,
/// <c>suspension.already_active</c>. Kilitsiz okuma: askı komutu aynı maçları kilitledikten sonra kararı güncel hâlden yeniden verir.
/// </summary>
public sealed class GetSuspensionPreviewHandler(ISuspensionStore suspensions, IAccountDeletionQueries deletions, TimeProvider timeProvider)
{
    public async Task<SuspensionPreview> HandleAsync(GetSuspensionPreviewQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var subject = await suspensions.GetSubjectAsync(query.UserId, cancellationToken) ?? throw PlayerErrors.NotFound();
        EnsureCanSuspend(subject.IsDeleted, subject.IsSuspended);

        var plan = await deletions.GetPreviewAsync(query.UserId, timeProvider.GetUtcNow(), cancellationToken);
        return new SuspensionPreview(subject.UserId, subject.FullName, subject.OpenReports, plan.Organized.Count, plan.Joined.Count + plan.HandedOver.Count);
    }

    internal static void EnsureCanSuspend(bool deleted, bool suspended)
    {
        if (deleted)
        {
            throw Domain.Common.DomainException.Conflict("profile.deleted", "The account has been deleted.");
        }

        if (suspended)
        {
            throw SuspensionPolicy.AlreadyActive();
        }
    }
}

/// <summary>Askıya al (V1 A): zorunlu iç not; dayanak = kişi hakkındaki açık bildirimler.</summary>
public sealed record SuspendUserCommand(Guid AdminId, Guid UserId, string? Note);

/// <summary>Olan: iptal edilen maç, ayrıldığı maç ve incelendi olan bildirim sayısı.</summary>
public sealed record SuspendUserResult(int CancelledMatches, int LeftMatches, int ReviewedReports);

/// <summary>
/// <c>POST /api/admin/users/{id}/suspension</c>. Sıra: iç not (400) → transaction: profil kilidi, ilk okuma (yoksa 404
/// <c>player.not_found</c>; silinmiş 409 <c>profile.deleted</c>; askıda 409 <c>suspension.already_active</c>) → yaklaşan maçlar
/// (önizleme, kilitsiz) → maçlar Id sırasıyla kilitlenir → bekleyen istekleri → hesap silmedeki kural (D2: organizatörü olduğu maç
/// iptal, kadrosunda olduğu maçtan çıkar; bildirimleri maç üzerinden) → profil askıda, açık bildirimler incelendi, kayıt → bütün
/// oturumlar kapanır. Hepsi ya birlikte ya hiç. Kilit sırası hesap silme ve engel ile aynı (önce profil): aynı anda gelen bir
/// arkadaşlık komutu ya askıdan önce biter ya da sonra "etkin değil" görür; aynı anda iki askıdan ikincisi 409.
/// Elde kalan access token en çok 15 dk; profil gerektiren her işlem "etkin profil" sorar, yalnızca okuma kalır (kabul edilen risk).
/// Commit'ten sonra kişiye "hesabın askıya alındı" maili (D5); geri alınan askı için mail gitmez.
/// </summary>
public sealed class SuspendUserHandler(
    IPlayerProfileRepository profiles,
    IAccountDeletionQueries deletions,
    IMatchRepository matches,
    IMatchRequestRepository requests,
    IReportStore reports,
    ISuspensionStore suspensions,
    IRefreshTokenStore sessions,
    ISuspensionMailer mailer,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IAdminActionLog actions,
    Squads.SquadDepartures departures)
{
    public async Task<SuspendUserResult> HandleAsync(SuspendUserCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        SuspensionPolicy.CleanNote(command.Note);

        SuspendUserResult result = null!;
        SuspensionContact? contact = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            switch (await profiles.LockAsync(command.UserId, ct))
            {
                case ProfileLockState.Missing:
                    throw PlayerErrors.NotFound();
                case ProfileLockState.Deleted:
                    GetSuspensionPreviewHandler.EnsureCanSuspend(deleted: true, suspended: false);
                    break;
                case ProfileLockState.Suspended:
                    GetSuspensionPreviewHandler.EnsureCanSuspend(deleted: false, suspended: true);
                    break;
            }

            var now = timeProvider.GetUtcNow();
            var plan = await deletions.GetPreviewAsync(command.UserId, now, ct);
            var squadIds = await departures.LockAsync(command.UserId, ct);
            var locked = await matches.GetManyForUpdateAsync(plan.MatchIdsToLock, ct);
            // Karar 42: üyelik kalır (askı kalkınca döner), kaptanlık ve yardımcılık geçer.
            var squads = await departures.DepartAsync(command.UserId, squadIds, keepMembership: true, now, ct);
            var pending = await requests.GetPendingOfPlayerAsync(command.UserId, plan.MatchIdsToLock, ct);
            var outcome = AccountDeletion.Apply(command.UserId, locked, pending, now, squads);

            var profile = await profiles.GetAsync(command.UserId, ct) ?? throw PlayerErrors.NotFound();
            var open = await reports.GetOpenAboutAsync(command.UserId, ct);
            suspensions.Add(SuspensionPolicy.Suspend(profile, command.AdminId, command.Note, open, now));
            actions.Add(AdminAction.OnMember(command.AdminId, AdminActionType.MemberSuspended, command.UserId, now));

            await sessions.EndAllSessionsAsync(command.UserId, ct);
            contact = await suspensions.GetContactAsync(command.UserId, ct);
            result = new SuspendUserResult(outcome.CancelledMatches, outcome.LeftMatches, open.Count);
        }, cancellationToken);

        if (contact is not null)
        {
            mailer.Send(contact, SuspensionMail.Suspended);
        }

        return result;
    }
}
