using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Application.Commands.Squads;

public sealed record ReportSquadCommand(Guid ActorId, Guid SquadId, string? Note)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, SquadId = {SquadId}, Note = ***");
        return true;
    }
}

/// <summary>
/// Uygunsuz takım adını bildirir; takımın adını gören herkes (davetli, maç sayfasına bakan). 400 not uzun; 403 profil yok; 404 takım yok; 409
/// <c>squad_report.already_open</c>; 429 günde 10. Takıma ve kaptana hiçbir şey söylenmez.
/// </summary>
public sealed class ReportSquadHandler(SquadSteps steps, ISquadRepository squads)
{
    public Task HandleAsync(ReportSquadCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return steps.RunAsync(command.ActorId, command.SquadId, [], null, async (squad, now, ct) =>
            squads.Add(SquadReport.Create(
                squad, command.ActorId, command.Note, await squads.HasOpenReportAsync(squad.Id, command.ActorId, ct),
                await squads.CountReportsSinceAsync(command.ActorId, now.AddDays(-1), ct), now)), cancellationToken);
    }
}

public enum SquadModerationAction { Dismiss = 1, ResetName = 2, Close = 3 }

public sealed record ModerateSquadCommand(Guid AdminId, Guid SquadId, SquadModerationAction? Action);

/// <summary>
/// Site yöneticisi bildirilen takımla ilgilenir: sorun yok, adı sıfırla ya da takımı kapat. Takımın açık bildirimleri kapanır, işlem kaydına
/// yazılır. Yalnızca bildirilmiş takım (409 <c>squad_report.none_open</c>): yönetici adı durup dururken değiştiremez. Kapatınca yaklaşan
/// maçlar iptal edilir ve herkese haber gider.
/// </summary>
public sealed class ModerateSquadHandler(
    ISquadRepository squads, IMatchRepository matches, IAdminActionLog actions, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(ModerateSquadCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Action is not { } action || !Enum.IsDefined(action))
        {
            throw DomainException.Validation("squad_report.invalid_action", "Choose what to do with the team.");
        }

        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await squads.LockAsync([command.SquadId], ct);
            var now = timeProvider.GetUtcNow();
            var upcoming = action == SquadModerationAction.Close
                ? await matches.GetManyForUpdateAsync(await squads.ListUpcomingMatchIdsAsync(command.SquadId, onRoster: null, now, ct), ct)
                : [];
            var squad = await squads.GetAsync(command.SquadId, ct) ?? throw SquadErrors.NotFound();
            var reports = await squads.ListOpenReportsAsync(squad.Id, ct);
            if (reports.Count == 0)
            {
                throw DomainException.Conflict("squad_report.none_open", "This team has no open report.");
            }

            var reportedName = reports.OrderBy(r => r.CreatedAt).Last().SquadName;
            switch (action)
            {
                case SquadModerationAction.ResetName:
                    squad.ResetName(now);
                    break;
                case SquadModerationAction.Close:
                    foreach (var match in upcoming)
                    {
                        match.Cancel(match.OrganizerUserId, now, await squads.ListComingAsync(match.Id, ct));
                    }

                    squad.CloseByAdmin(now);
                    await squads.DeleteOffersAsync(squad.Id, ct);
                    break;
            }

            foreach (var report in reports)
            {
                report.MarkReviewed(now);
            }

            actions.Add(AdminAction.OnSquad(command.AdminId, action switch
            {
                SquadModerationAction.ResetName => AdminActionType.SquadNameReset,
                SquadModerationAction.Close => AdminActionType.SquadClosed,
                _ => AdminActionType.SquadReportDismissed,
            }, reportedName, now));
        }, cancellationToken);
    }
}
