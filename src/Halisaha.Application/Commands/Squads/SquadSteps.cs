using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Squads;

/// <summary>
/// Takım komutlarının ortak iskeleti (Karar 42): komutu verenin (ve gerekiyorsa öteki kişinin) profili → takım → takımın maçları kilitlenir,
/// ancak ondan sonra yüklenir. Sıra AGENTS.md'deki: profil → takım → maç.
/// </summary>
public sealed class SquadSteps(
    IFriendRepository friends, ISquadRepository squads, IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    /// <param name="playerIds">Kilitlenecek öteki kişiler: üyelik sayısı ya da rolü değişecekler.</param>
    /// <param name="missingOther">Öteki kişinin hesabı etkin değilse; <c>null</c>: sorulmaz.</param>
    public Task RunAsync(
        Guid actorId, Guid squadId, IReadOnlyCollection<Guid> playerIds, Func<Exception>? missingOther,
        Func<Squad, DateTimeOffset, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await LockProfilesAsync(actorId, playerIds, missingOther, ct);
            await squads.LockAsync([squadId], ct);
            var squad = await squads.GetAsync(squadId, ct) ?? throw SquadErrors.NotFound();
            await change(squad, timeProvider.GetUtcNow(), ct);
        }, cancellationToken);

    /// <summary>Kişi takımdan çıkıyor: başlamamış takım maçları da kilitlenir ve kişi onlardan da çıkar (42-8).</summary>
    /// <param name="remove">Üyeliği kaldıran kural (ayrılma ya da çıkarma).</param>
    public Task RemoveMemberAsync(
        Guid actorId, Guid squadId, Guid playerId, Action<Squad, DateTimeOffset> remove, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await LockProfilesAsync(actorId, [playerId], missingOther: null, ct);
            await squads.LockAsync([squadId], ct);
            var now = timeProvider.GetUtcNow();
            var upcoming = await squads.ListUpcomingMatchIdsAsync(squadId, onRoster: null, now, ct);
            var locked = await matches.GetManyForUpdateAsync(upcoming, ct);
            var squad = await squads.GetAsync(squadId, ct) ?? throw SquadErrors.NotFound();
            remove(squad, now);
            foreach (var match in locked)
            {
                SquadRosters.LeaveWithSquad(match, squad, playerId, now);
            }

            await squads.DeleteAnswersAsync(playerId, upcoming, ct);
        }, cancellationToken);

    private async Task LockProfilesAsync(
        Guid actorId, IReadOnlyCollection<Guid> others, Func<Exception>? missingOther, CancellationToken cancellationToken)
    {
        var locked = await friends.LockPlayersAsync([actorId, .. others], cancellationToken);
        if (!locked.Contains(actorId))
        {
            throw ProfileErrors.Required();
        }

        if (missingOther is not null && others.Any(id => !locked.Contains(id)))
        {
            throw missingOther();
        }
    }
}

/// <summary>
/// Hesap silinirken ya da askıya alınırken kişinin takımları (42-8). İki adım, çünkü araya maçların kilidi girer:
/// <see cref="LockAsync"/> → maçlar kilitlenir → <see cref="DepartAsync"/> → <see cref="AccountDeletion"/>.
/// </summary>
public sealed class SquadDepartures(ISquadRepository squads)
{
    /// <returns>Kilitlenen takımlar.</returns>
    public async Task<IReadOnlyList<Guid>> LockAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Profili kilitli olan yeni bir takıma giremez: liste kilitten önce okunabilir.
        var ids = await squads.ListIdsOfAsync(userId, cancellationToken);
        await squads.LockAsync(ids, cancellationToken);
        return ids;
    }

    public async Task<IReadOnlyList<Squad>> DepartAsync(
        Guid userId, IReadOnlyList<Guid> squadIds, bool keepMembership, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(squadIds);
        var departed = new List<Squad>();
        foreach (var squadId in squadIds)
        {
            var squad = await squads.GetAsync(squadId, cancellationToken)
                ?? throw new InvalidOperationException($"Team {squadId} disappeared while it was locked.");
            squad.Depart(userId, await squads.ListActiveMembersAsync(squadId, cancellationToken), keepMembership, now);
            await squads.DeleteAnswersAsync(
                userId, await squads.ListUpcomingMatchIdsAsync(squadId, onRoster: null, now, cancellationToken), cancellationToken);
            departed.Add(squad);
        }

        return departed;
    }
}
