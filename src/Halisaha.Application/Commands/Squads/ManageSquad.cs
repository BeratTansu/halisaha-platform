using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Application.Commands.Squads;

public sealed record CreateSquadCommand(Guid ActorId, string? Name, int? DistrictId, JerseyColor? Color, Tempo? Tempo);

/// <summary>
/// Takım kurar; kuran kaptan olur. 400 ad, renk, tempo ya da ilçe; 403 <c>profile.required</c>; 409 <c>squad.too_many_memberships</c> (10),
/// <c>squad.too_many_captaincies</c> (3). Profil kilidi: aynı anda iki "takım kur" sınırı birlikte aşamaz.
/// </summary>
public sealed class CreateSquadHandler(
    IFriendRepository friends, ISquadRepository squads, ILocationQueries locations, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task<Guid> HandleAsync(CreateSquadCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await SquadDistrict.EnsureExistsAsync(locations, command.DistrictId, cancellationToken);
        var id = Guid.Empty;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (!(await friends.LockPlayersAsync([command.ActorId], ct)).Contains(command.ActorId))
            {
                throw ProfileErrors.Required();
            }

            var (memberships, captaincies) = await squads.CountOfAsync(command.ActorId, ct);
            var squad = Squad.Create(
                command.ActorId, command.Name, command.DistrictId ?? 0, command.Color ?? 0, command.Tempo, memberships, captaincies,
                timeProvider.GetUtcNow());
            squads.Add(squad);
            id = squad.Id;
        }, cancellationToken);
        return id;
    }
}

public sealed record EditSquadCommand(Guid ActorId, Guid SquadId, string? Name, int? DistrictId, JerseyColor? Color, Tempo? Tempo);

/// <summary>Kaptan adı, ilçeyi, rengi ve tempoyu değiştirir (tam güncelleme).</summary>
public sealed class EditSquadHandler(SquadSteps steps, ILocationQueries locations)
{
    public async Task HandleAsync(EditSquadCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await SquadDistrict.EnsureExistsAsync(locations, command.DistrictId, cancellationToken);
        await steps.RunAsync(command.ActorId, command.SquadId, [], null, (squad, _, _) =>
        {
            squad.Edit(command.ActorId, command.Name, command.DistrictId ?? 0, command.Color ?? 0, command.Tempo);
            return Task.CompletedTask;
        }, cancellationToken);
    }
}

public sealed record CloseSquadCommand(Guid ActorId, Guid SquadId);

/// <summary>Kaptan takımı kapatır; yaklaşan maç varsa 409 <c>squad.has_upcoming_match</c>. Bekleyen davetler ve bağlantı da gider.</summary>
public sealed class CloseSquadHandler(SquadSteps steps, ISquadRepository squads)
{
    public Task HandleAsync(CloseSquadCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunAsync(command.ActorId, command.SquadId, [], null, async (squad, now, ct) =>
        {
            var upcoming = await squads.ListUpcomingMatchIdsAsync(squad.Id, onRoster: null, now, ct);
            squad.Close(command.ActorId, upcoming.Count > 0, now);
            await squads.DeleteOffersAsync(squad.Id, ct);
        }, cancellationToken);
    }
}

public sealed record LeaveSquadCommand(Guid ActorId, Guid SquadId);

/// <summary>Üye ayrılır; başlamamış takım maçlarından da çıkar, organizatörü olduğu maç başka bir yöneticiye geçer.</summary>
public sealed class LeaveSquadHandler(SquadSteps steps)
{
    public Task HandleAsync(LeaveSquadCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RemoveMemberAsync(
            command.ActorId, command.SquadId, command.ActorId, (squad, now) => squad.Leave(command.ActorId, now), cancellationToken);
    }
}

public sealed record RemoveSquadMemberCommand(Guid ActorId, Guid SquadId, Guid PlayerId);

/// <summary>Kaptan üyeyi çıkarır; o da başlamamış takım maçlarından çıkar ve davet bağlantısıyla geri giremez.</summary>
public sealed class RemoveSquadMemberHandler(SquadSteps steps)
{
    public Task HandleAsync(RemoveSquadMemberCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RemoveMemberAsync(
            command.ActorId, command.SquadId, command.PlayerId, (squad, now) => squad.Remove(command.ActorId, command.PlayerId, now), cancellationToken);
    }
}

public sealed record SetDeputyCommand(Guid ActorId, Guid SquadId, Guid PlayerId, bool Enabled);

public sealed class SetDeputyHandler(SquadSteps steps)
{
    public Task HandleAsync(SetDeputyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunAsync(command.ActorId, command.SquadId, [], null, (squad, now, _) =>
        {
            squad.SetDeputy(command.ActorId, command.PlayerId, command.Enabled, now);
            return Task.CompletedTask;
        }, cancellationToken);
    }
}

public sealed record TransferCaptaincyCommand(Guid ActorId, Guid SquadId, Guid PlayerId);

/// <summary>Kaptanlığı devreder. Yeni kaptanın hesabı etkin olmalı (askıdaki kaptan takımı kilitlerdi): değilse 404.</summary>
public sealed class TransferCaptaincyHandler(SquadSteps steps, ISquadRepository squads)
{
    public Task HandleAsync(TransferCaptaincyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunAsync(command.ActorId, command.SquadId, [command.PlayerId], SquadErrors.MemberNotFound, async (squad, now, ct) =>
            squad.Transfer(command.ActorId, command.PlayerId, (await squads.CountOfAsync(command.PlayerId, ct)).Captaincies, now), cancellationToken);
    }
}

internal static class SquadDistrict
{
    public static async Task EnsureExistsAsync(ILocationQueries locations, int? districtId, CancellationToken cancellationToken)
    {
        if (districtId is { } id && !await locations.DistrictExistsAsync(id, cancellationToken))
        {
            throw ProfileErrors.DistrictNotFound();
        }
    }
}
