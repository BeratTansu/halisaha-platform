using FluentValidation;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Matches;

/// <summary>
/// Organizatörün bir +1 için tahmin ettiği seviye (Dilim 18, karar 18-3). Yalnızca bu istekte kullanılır, hiçbir yere yazılmaz:
/// üye olmayan biri hakkında saklanan değerlendirme olmasın diye.
/// </summary>
public sealed record GuestLevelEntry(Guid GuestId, int? Level);

public sealed record PreviewTeamBalanceQuery(Guid ActorId, Guid MatchId, IReadOnlyList<GuestLevelEntry?>? GuestLevels = null);

/// <summary>
/// Dengeleme önerisi: kadro, önerilen sahasıyla (<see cref="MatchRosterResult.Lineup"/>; yerler bu kadronun sırasını taşır; iki
/// takımın dizilişi sahada), dengenin puanı ve ölçütleri (Dilim 25, karar 25-2 A) ve takım düzeyindeki sayılar (karar 18-6:
/// oyuncu başına güç yok).
/// </summary>
public sealed record TeamBalancePreview(
    MatchRosterResult Roster, int DifferencePercent, int GoalkeepersA, int GoalkeepersB, int Moved, BalanceScore Balance);

/// <summary>Şekil: liste yoksa boş; her satırda +1 ve 1–5 seviye; aynı +1 iki kez yok.</summary>
public sealed class PreviewTeamBalanceQueryValidator : AbstractValidator<PreviewTeamBalanceQuery>
{
    public PreviewTeamBalanceQueryValidator()
    {
        RuleFor(q => q.GuestLevels!)
            .Must(levels => levels.Count <= MatchRules.MaxCapacity)
            .WithMessage($"At most {MatchRules.MaxCapacity} guest levels.")
            .Must(levels => levels.Where(l => l is not null).Select(l => l!.GuestId).Distinct().Count() == levels.Count(l => l is not null))
            .WithMessage("A guest can have only one level.")
            .When(q => q.GuestLevels is not null);

        RuleForEach(q => q.GuestLevels)
            .Must(l => l is not null && l.GuestId != Guid.Empty)
            .WithMessage("Each guest level needs a guest.")
            .Must(l => l is null || l.Level is >= MatchRules.MinSkillLevel and <= MatchRules.MaxSkillLevel)
            .WithMessage($"Level must be between {MatchRules.MinSkillLevel} and {MatchRules.MaxSkillLevel}.");
    }
}

/// <summary>
/// "Takımları dengele" (Dilim 18; Dilim 25'ten beri genetik algoritmayla, karar 31). HİÇBİR ŞEY YAZMAZ: öneriyi hesaplar,
/// organizatör "Uygula" deyince istemci onu mevcut <c>PUT …/lineup</c> ile kaydeder ("hesaplayan kapı yazmaz, yazan kapı tek
/// olur"). Kadro arada değiştiyse o kapı 409 <c>lineup.roster_changed</c> der.
/// <para>
/// Sıra: şekil (400) → <see cref="TeamBalanceInputs"/>. Dengeleme takımları, dizilişleri ve herkesin yerini birlikte seçer;
/// organizatör bir diziliş seçmişse (ve bu büyüklüğe uyuyorsa) o diziliş kalır. Tohum maçın kimliği: aynı kadroda her basış aynı
/// öneriyi verir.
/// </para>
/// </summary>
public sealed class PreviewTeamBalanceHandler(IValidator<PreviewTeamBalanceQuery> validator, TeamBalanceInputs inputs)
{
    public async Task<TeamBalancePreview> HandleAsync(PreviewTeamBalanceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        await validator.ValidateAndThrowAsync(query, cancellationToken);
        var setup = await inputs.LoadAsync(query.ActorId, query.MatchId, query.GuestLevels, cancellationToken);
        var roster = setup.Roster;

        var chosenA = roster.FormationA is { } a && Formations.Fits(a, setup.TeamSize) ? a : null;
        var chosenB = roster.FormationB is { } b && Formations.Fits(b, setup.TeamSize) ? b : null;
        var problem = setup.Problem(chosenA, chosenB);
        var result = GeneticTeamBalancer.Balance(problem, GeneticTeamBalancer.SeedOf(query.MatchId));

        // Önerinin sahası: herkesin takımı, hattı ve sırası algoritmanın; Lineups aynısını kurar (yer var ve boş).
        var places = result.Arrangement.Placements().ToDictionary(p => p.Id);
        var guests = roster.GuestList;
        var proposed = Lineups.Arrange(roster.Type, roster.Capacity,
            [.. guests.Select((g, i) => new LineupGuest(i, g.Position, places[g.Id].Team, places[g.Id].Line, places[g.Id].Order))],
            [.. roster.Players.Select((p, i) => new LineupPlayer(
                i, p.Position, places[p.PlayerId!.Value].Team, places[p.PlayerId!.Value].Line, places[p.PlayerId!.Value].Order))],
            result.Arrangement.FormationA, result.Arrangement.FormationB);

        var byId = problem.Players.ToDictionary(p => p.Id);
        double StrengthOf(Team team) => places.Values.Where(p => p.Team == team).Sum(p => byId[p.Id].Strength);
        int KeepersOf(Team team) => places.Values.Count(p => p.Team == team && byId[p.Id].Primary == Position.Goalkeeper);

        return new TeamBalancePreview(
            roster with { Lineup = proposed },
            TeamBalance.PercentOf(StrengthOf(Team.A), StrengthOf(Team.B)),
            KeepersOf(Team.A),
            KeepersOf(Team.B),
            result.Moved,
            result.Score);
    }
}
