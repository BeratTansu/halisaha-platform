using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Infrastructure.Tests;

/// <summary>
/// Dilim 22: tamamlama tercih edilen pozisyonları ister (oynanan kadro), puan özellikleri ve takım kuralını. Bunların önemsiz
/// olduğu testler için kısa yollar; oynanan kadroyu ve özellikleri sınayan testler gerçek değerleri verir.
/// </summary>
internal static class MatchTestExtensions
{
    /// <summary>Herkes orta saha tercih ediyormuş gibi tamamlar.</summary>
    public static void Complete(this Match match, Guid actorId, DateTimeOffset now) =>
        match.Complete(actorId, match.Participations.ToDictionary(p => p.PlayerId, _ => Position.Midfielder), now);

    /// <summary>
    /// Tamamlar ve oynanan kadroda herkesi (+1'ler dahil) A takımına koyar (organizatör kalede): herkes herkesi puanlayabilsin
    /// (N22-7, yalnızca kendi takımı). Kadro takım büyüklüğünü aşmamalı.
    /// </summary>
    public static void CompleteAsOneTeam(this Match match, Guid actorId, DateTimeOffset now)
    {
        match.Complete(actorId, now);
        var formation = match.PlayedFormationA!;
        var slots = new[] { Position.Goalkeeper, Position.Defender, Position.Midfielder, Position.Forward }
            .SelectMany(line => Enumerable.Range(0, formation.SlotsFor(line)).Select(order => (Line: line, Order: order)))
            .ToList();
        var members = RosterOrder.Sort(match.Participations, match.OrganizerUserId);
        var placements = members.Select((p, i) => new LineupPlacement(p.PlayerId, Team.A, slots[i].Line, slots[i].Order)).ToList();
        var guests = match.Guests.OrderBy(g => g.Ordinal)
            .Select((g, i) => new GuestPlacement(g.Id, Team.A, slots[members.Count + i].Line, slots[members.Count + i].Order))
            .ToList();
        match.ConfirmPlayedLineup(actorId, new LineupPlan(formation, match.PlayedFormationB, placements, guests), now);
    }
}

/// <summary>Puan, beklenen özellikler genel puanla dolu (istemcinin başlangıç hâli, \"değiştirilmedi\").</summary>
internal static class TestRatings
{
    public static Rating Rate(Match match, Guid raterId, Guid rateeId, int score, IReadOnlyCollection<Rating> history, DateTimeOffset now) =>
        RatingPolicy.Rate(match, raterId, rateeId, score, Defaults(match, rateeId, score), history, now);

    public static IReadOnlyList<AttributeRatingInput> Defaults(Match match, Guid rateeId, int score) =>
        [.. RatingAttributes.Expected(match, rateeId)
            .Select(a => new AttributeRatingInput(a, Math.Clamp(score, MatchRules.MinScore, MatchRules.MaxScore), false))];
}
