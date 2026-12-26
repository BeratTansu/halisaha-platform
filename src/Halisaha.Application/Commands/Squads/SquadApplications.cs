using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Application.Commands.Squads;

/// <param name="Positions">Aranan mevkiler; <c>null</c> ilanı kapatır.</param>
public sealed record SeekPlayersCommand(Guid ActorId, Guid SquadId, IReadOnlyList<PositionSet>? Positions);

/// <summary>"Topçu arıyoruz" ilanını açar, yeniler ya da kapatır (Karar 42, Paket 3). 400 mevki; 403/404 takım; 409 <c>squad.full</c>.</summary>
public sealed class SeekPlayersHandler(SquadSteps steps)
{
    public Task HandleAsync(SeekPlayersCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunAsync(command.ActorId, command.SquadId, [], null, (squad, now, _) =>
        {
            if (command.Positions is { } positions)
            {
                squad.SeekPlayers(command.ActorId, positions.Aggregate(PositionSet.None, (all, p) => all | p), now);
            }
            else
            {
                squad.StopSeekingPlayers(command.ActorId);
            }

            return Task.CompletedTask;
        }, cancellationToken);
    }
}

public sealed record ApplyToSquadCommand(Guid ActorId, Guid SquadId);

/// <param name="Id">Başvurunun Id'si; takım zaten davet etmişse <c>null</c>: iki taraf da istiyor, oyuncu doğrudan girdi.</param>
public sealed record ApplyToSquadResult(Guid? Id);

/// <summary>
/// Takıma başvurur. İlan açık olmalı ya da oyuncu son 14 günde bu takımın maçında oynamış olmalı. 403 <c>profile.required</c>; 404 takım yok;
/// 409 <c>profile.position_required</c>, <c>squad.not_seeking_players</c>, <c>squad.application_pending</c>,
/// <c>squad.application_unavailable</c> (engel, ret beklemesi, çıkarılmış), <c>squad.too_many_applications</c>, <c>squad.full</c>,
/// <c>squad.already_member</c>, <c>squad.too_many_memberships</c>.
/// </summary>
public sealed class ApplyToSquadHandler(SquadSteps steps, ISquadRepository squads, IUserQueries users)
{
    public async Task<ApplyToSquadResult> HandleAsync(ApplyToSquadCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await users.NeedsPositionAsync(command.ActorId, cancellationToken))
        {
            throw ProfileErrors.PositionRequired();
        }

        Guid? id = null;
        // Oyuncunun profil kilidi: aynı anda iki başvuru beş sınırını birlikte aşamaz.
        await steps.RunAsync(command.ActorId, command.SquadId, [], null, async (squad, now, ct) =>
        {
            var blocked = !squad.IsClosed && await squads.IsBlockedWithAnyAsync(command.ActorId, squad.Managers, ct);
            var memberships = (await squads.CountOfAsync(command.ActorId, ct)).Memberships;
            var invitation = (await squads.ListInvitationsAsync(squad.Id, command.ActorId, ct)).SingleOrDefault(i => i.IsOpenAt(now));
            if (invitation is not null && !squad.IsClosed && !blocked)
            {
                invitation.Accept(squad, command.ActorId, memberships, blocked: false, now);
                squads.Remove(invitation);
                return;
            }

            await squads.DeleteEndedApplicationsAsync(squad.Id, command.ActorId, now, ct);
            var application = SquadApplication.Send(
                squad, command.ActorId, await squads.ListApplicationsAsync(squad.Id, command.ActorId, ct),
                new ApplicantFacts(
                    memberships, await squads.CountPendingApplicationsAsync(command.ActorId, now, ct),
                    await squads.HasPlayedSinceAsync(squad.Id, command.ActorId, now - SquadApplication.AfterMatch, ct), blocked),
                now);
            squads.Add(application);
            id = application.Id;
        }, cancellationToken);
        return new ApplyToSquadResult(id);
    }
}

public sealed record WithdrawSquadApplicationCommand(Guid ActorId, Guid ApplicationId);

/// <summary>Başvuran vazgeçer. Başkasının ya da bitmiş başvuru 404 <c>squad.application_not_found</c>.</summary>
public sealed class WithdrawSquadApplicationHandler(SquadSteps steps, ISquadRepository squads, ISquadQueries queries)
{
    public async Task HandleAsync(WithdrawSquadApplicationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var row = await queries.GetApplicationEndsAsync(command.ApplicationId, cancellationToken) ?? throw SquadErrors.ApplicationNotFound();
        await steps.RunAsync(command.ActorId, row.SquadId, [], null, async (_, now, ct) =>
        {
            var application = await squads.GetApplicationAsync(command.ApplicationId, ct) ?? throw SquadErrors.ApplicationNotFound();
            application.Withdraw(command.ActorId, now);
            squads.Remove(application);
        }, cancellationToken);
    }
}

public sealed record AnswerSquadApplicationCommand(Guid ActorId, Guid SquadId, Guid ApplicationId, bool Accept);

/// <summary>
/// Yönetici başvuruyu cevaplar. 403 <c>squad.not_manager</c>; 404 takım ya da başvuru yok (geri çekilmiş, süresi dolmuş, engel, hesabı
/// etkin değil); 409 <c>squad.full</c>, <c>squad.too_many_memberships</c>.
/// </summary>
public sealed class AnswerSquadApplicationHandler(SquadSteps steps, ISquadRepository squads, ISquadQueries queries)
{
    public async Task HandleAsync(AnswerSquadApplicationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        // Kim, neden önce: yetkisi olmayan başvurunun var olup olmadığını öğrenmesin.
        await Queries.Opponents.SquadAccess.EnsureManagerAsync(queries, command.SquadId, command.ActorId, cancellationToken);
        var row = await queries.GetApplicationEndsAsync(command.ApplicationId, cancellationToken);
        if (row is not { } ends || ends.SquadId != command.SquadId)
        {
            throw SquadErrors.ApplicationNotFound();
        }

        await steps.RunAsync(command.ActorId, command.SquadId, [ends.PlayerId], SquadErrors.ApplicationNotFound, async (squad, now, ct) =>
        {
            var application = await squads.GetApplicationAsync(command.ApplicationId, ct) ?? throw SquadErrors.ApplicationNotFound();
            if (!command.Accept)
            {
                application.Reject(squad, command.ActorId, now);
                return;
            }

            application.Accept(
                squad, command.ActorId, (await squads.CountOfAsync(ends.PlayerId, ct)).Memberships,
                await squads.IsBlockedWithAnyAsync(ends.PlayerId, squad.Managers, ct), now);
            squads.Remove(application);
        }, cancellationToken);
    }
}
