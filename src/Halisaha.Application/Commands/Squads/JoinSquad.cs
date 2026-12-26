using Halisaha.Application.Abstractions.Squads;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Squads;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Squads;

public sealed record CreateSquadLinkCommand(Guid ActorId, Guid SquadId);

/// <summary>Yönetici yeni bağlantı açar; eskisi aynı anda geçersiz olur.</summary>
public sealed class CreateSquadLinkHandler(SquadSteps steps, ISquadRepository squads, ISquadLinkTokens tokens)
{
    public async Task<SquadLinkResult> HandleAsync(CreateSquadLinkCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        SquadLink created = null!;
        await steps.RunAsync(command.ActorId, command.SquadId, [], null, async (squad, now, ct) =>
        {
            squad.EnsureManager(command.ActorId);
            await squads.RevokeLinksAsync(squad.Id, now, ct);
            created = new SquadLink(squad.Id, now);
            squads.Add(created);
        }, cancellationToken);
        return new SquadLinkResult(tokens.Issue(created.Id), created.ExpiresAt, 0);
    }
}

public sealed record RevokeSquadLinkCommand(Guid ActorId, Guid SquadId);

public sealed class RevokeSquadLinkHandler(SquadSteps steps, ISquadRepository squads)
{
    public Task HandleAsync(RevokeSquadLinkCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunAsync(command.ActorId, command.SquadId, [], null, (squad, now, ct) =>
        {
            squad.EnsureManager(command.ActorId);
            return squads.RevokeLinksAsync(squad.Id, now, ct);
        }, cancellationToken);
    }
}

public sealed record JoinSquadByLinkCommand(Guid ActorId, string? Token);

/// <param name="AlreadyMember">Bağlantıya ikinci dokunuş: zaten takımdaydı.</param>
public sealed record JoinSquadResult(Guid SquadId, string Name, bool AlreadyMember);

/// <summary>
/// Bağlantıyla katılır, onay beklemeden. 404 <c>squad.link_invalid</c> (bozuk, süresi dolmuş, iptal, kapanmış takım ya da yöneticilerden biriyle
/// engel); 409 <c>squad.removed_before</c>, <c>squad.full</c>, <c>squad.too_many_memberships</c>; 403 <c>profile.required</c>.
/// </summary>
public sealed class JoinSquadByLinkHandler(SquadSteps steps, ISquadRepository squads, ISquadQueries queries, ISquadLinkTokens tokens)
{
    public async Task<JoinSquadResult> HandleAsync(JoinSquadByLinkCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!tokens.TryRead(command.Token, out var linkId) || await queries.GetLinkSquadIdAsync(linkId, cancellationToken) is not { } squadId)
        {
            throw SquadErrors.LinkInvalid();
        }

        JoinSquadResult result = null!;
        await steps.RunAsync(command.ActorId, squadId, [], null, async (squad, now, ct) =>
        {
            var link = await squads.GetLinkAsync(linkId, ct) ?? throw SquadErrors.LinkInvalid();
            var joined = squad.JoinByLink(
                link, command.ActorId, (await squads.CountOfAsync(command.ActorId, ct)).Memberships,
                !squad.IsClosed && await squads.IsBlockedWithAnyAsync(command.ActorId, squad.Managers, ct), now);
            await squads.DeleteApplicationsAsync(squad.Id, command.ActorId, ct); // artık üye: başvurusu cevap beklemez
            result = new JoinSquadResult(squad.Id, squad.Name, !joined);
        }, cancellationToken);
        return result;
    }
}

/// <summary>Kişisel davet: arkadaşın, birlikte oynadığın ya da son 14 günde takımın maçında oynayan biri Id'siyle, başkası verdiği oyuncu koduyla (maç davetindeki iki yol).</summary>
public sealed record InviteToSquadCommand(Guid ActorId, Guid SquadId, Guid? PlayerId, string? PlayerCode);

/// <summary>
/// 400 ikisi birden ya da hiçbiri, kod biçimi; 403 <c>invitation.not_teammate</c>, <c>squad.not_manager</c>; 404 oyuncu ya da takım yok; 409
/// <c>squad.already_member</c>, <c>squad.invitation_pending</c>, <c>squad.invitation_unavailable</c>, <c>squad.full</c>.
/// </summary>
public sealed class InviteToSquadHandler(
    SquadSteps steps, ISquadRepository squads, IUserQueries users, IFriendQueries friends, ITeammateQueries teammates, TimeProvider timeProvider)
{
    /// <returns>Davetin Id'si; kişi zaten başvurmuşsa <c>null</c>: iki taraf da istiyor, doğrudan girdi.</returns>
    public async Task<Guid?> HandleAsync(InviteToSquadCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var playerId = await ResolveAsync(command, cancellationToken);
        Guid? id = null;
        await steps.RunAsync(command.ActorId, command.SquadId, [playerId], PlayerErrors.NotFound, async (squad, now, ct) =>
        {
            squad.EnsureManager(command.ActorId);
            var blocked = await squads.IsBlockedWithAnyAsync(playerId, squad.Managers, ct);
            var application = (await squads.ListApplicationsAsync(squad.Id, playerId, ct)).SingleOrDefault(a => a.IsOpenAt(now));
            if (application is not null && !blocked)
            {
                application.Accept(squad, command.ActorId, (await squads.CountOfAsync(playerId, ct)).Memberships, blocked: false, now);
                squads.Remove(application);
                return;
            }

            await squads.DeleteEndedInvitationsAsync(squad.Id, playerId, now, ct);
            var invitation = SquadInvitation.Send(
                squad, command.ActorId, playerId, await squads.ListInvitationsAsync(squad.Id, playerId, ct), blocked, now);
            squads.Add(invitation);
            id = invitation.Id;
        }, cancellationToken);
        return id;
    }

    private async Task<Guid> ResolveAsync(InviteToSquadCommand command, CancellationToken cancellationToken)
    {
        if (command.PlayerId is { } playerId && string.IsNullOrWhiteSpace(command.PlayerCode))
        {
            // Var olmayan Id de 403 alır: tahmin eden biri "bu kişi var mı" öğrenemez.
            return playerId == command.ActorId
                   || await friends.AreFriendsAsync(command.ActorId, playerId, cancellationToken)
                   || await teammates.PlayedTogetherAsync(command.ActorId, playerId, cancellationToken)
                   || await squads.HasPlayedSinceAsync(
                       command.SquadId, playerId, timeProvider.GetUtcNow() - SquadApplication.AfterMatch, cancellationToken)
                ? playerId
                : throw InvitationErrors.NotTeammate();
        }

        if (command.PlayerId is not null || !PlayerCodes.TryNormalize(command.PlayerCode, out var code))
        {
            throw PlayerErrors.InvalidCode();
        }

        return (await users.FindPlayerByCodeAsync(code, cancellationToken) ?? throw PlayerErrors.NotFound()).PlayerId;
    }
}

public sealed record WithdrawSquadInvitationCommand(Guid ActorId, Guid SquadId, Guid InvitationId);

/// <summary>Yönetici cevapsız daveti geri çeker; davetliye haber gitmez.</summary>
public sealed class WithdrawSquadInvitationHandler(SquadSteps steps, ISquadRepository squads)
{
    public Task HandleAsync(WithdrawSquadInvitationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunAsync(command.ActorId, command.SquadId, [], null, async (squad, now, ct) =>
        {
            squad.EnsureManager(command.ActorId);
            var invitation = await squads.GetInvitationAsync(command.InvitationId, ct);
            if (invitation is null || invitation.SquadId != squad.Id || !invitation.IsOpenAt(now))
            {
                throw SquadErrors.InvitationNotFound();
            }

            squads.Remove(invitation);
        }, cancellationToken);
    }
}

public sealed record AnswerSquadInvitationCommand(Guid ActorId, Guid InvitationId, bool Accept);

/// <summary>Davetli cevaplar. Başkasının, süresi dolmuş ya da geri çekilmiş davet 404 <c>squad.invitation_not_found</c>.</summary>
public sealed class AnswerSquadInvitationHandler(SquadSteps steps, ISquadRepository squads, ISquadQueries queries)
{
    public async Task HandleAsync(AnswerSquadInvitationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var squadId = await queries.GetInvitationSquadIdAsync(command.InvitationId, cancellationToken) ?? throw SquadErrors.InvitationNotFound();
        await steps.RunAsync(command.ActorId, squadId, [], null, async (squad, now, ct) =>
        {
            var invitation = await squads.GetInvitationAsync(command.InvitationId, ct) ?? throw SquadErrors.InvitationNotFound();
            if (!command.Accept)
            {
                invitation.Reject(command.ActorId, now);
                return;
            }

            invitation.Accept(
                squad, command.ActorId, (await squads.CountOfAsync(command.ActorId, ct)).Memberships,
                !squad.IsClosed && await squads.IsBlockedWithAnyAsync(command.ActorId, squad.Managers, ct), now);
            squads.Remove(invitation);
            await squads.DeleteApplicationsAsync(squad.Id, command.ActorId, ct);
        }, cancellationToken);
    }
}
