using FluentValidation;
using Halisaha.Application.Commands.Matches;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Matches;

/// <summary>
/// Organizatörün taslağının dengesi (Dilim 25, karar 25-2 A): öneriyi elle değiştirdikçe "Denge 92 / 100" güncellenir.
/// <paramref name="Lineup"/> kadro düzeninin gövdesiyle aynı (<c>PUT …/lineup</c>); <paramref name="GuestLevels"/> önizlemedeki gibi.
/// </summary>
public sealed record ScoreTeamBalanceQuery(
    Guid ActorId, Guid MatchId, ArrangeLineupCommand Lineup, IReadOnlyList<GuestLevelEntry?>? GuestLevels = null);

/// <summary>
/// HİÇBİR ŞEY YAZMAZ. Sıra: taslağın şekli ve +1 seviyeleri (400, kendi anahtarlarıyla: <c>placements[0]</c>,
/// <c>guestLevels[0]</c>) → diziliş metni bozuk (400 <c>lineup.invalid_formation</c>) → <see cref="TeamBalanceInputs"/> (404, 403,
/// 409) → <c>PUT …/lineup</c>'ın düzen kuralları (400 <c>lineup.*</c>; kadroda olmayan biri 409 <c>lineup.roster_changed</c>).
/// Saha kayıttaki kuralla kurulur (<see cref="Lineups"/>): taslakta yeri olmayanı kural yerleştirir; puan o sahanın puanıdır.
/// </summary>
public sealed class ScoreTeamBalanceHandler(
    IValidator<ArrangeLineupCommand> lineupValidator,
    IValidator<PreviewTeamBalanceQuery> levelsValidator,
    TeamBalanceInputs inputs)
{
    public async Task<BalanceScore> HandleAsync(ScoreTeamBalanceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(query.Lineup);
        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        await lineupValidator.ValidateAndThrowAsync(query.Lineup, cancellationToken);
        await levelsValidator.ValidateAndThrowAsync(new PreviewTeamBalanceQuery(query.ActorId, query.MatchId, query.GuestLevels), cancellationToken);

        var plan = ArrangeLineupHandler.ToPlan(query.Lineup);
        var setup = await inputs.LoadAsync(query.ActorId, query.MatchId, query.GuestLevels, cancellationToken);
        var roster = setup.Roster;
        var guests = roster.GuestList;

        setup.Match.EnsureValidLineup(plan); // PUT …/lineup ile aynı kontroller ve hatalar
        var players = plan.Placements.ToDictionary(p => p.PlayerId);
        var guestPlaces = plan.Guests.ToDictionary(p => p.GuestId);

        var lineup = Lineups.Arrange(roster.Type, roster.Capacity,
            [.. guests.Select((g, i) => guestPlaces.TryGetValue(g.Id, out var spot)
                ? new LineupGuest(i, g.Position, spot.Team, spot.Line, spot.Order)
                : new LineupGuest(i, g.Position))],
            [.. roster.Players.Select((p, i) => players.TryGetValue(p.PlayerId!.Value, out var spot)
                ? new LineupPlayer(i, p.Position, spot.Team, spot.Line, spot.Order)
                : new LineupPlayer(i, p.Position, null))],
            plan.FormationA, plan.FormationB);

        var arrangement = BalanceArrangement.From(lineup, setup.IdOf);
        return BalanceCriteria.Evaluate(setup.Problem(arrangement.FormationA, arrangement.FormationB), arrangement);
    }
}
