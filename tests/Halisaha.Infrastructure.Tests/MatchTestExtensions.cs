using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Infrastructure.Tests;

/// <summary>
/// Dilim 22: tamamlama tercih edilen pozisyonları ister (oynanan kadro). Pozisyonun önemsiz olduğu testler için herkes orta saha;
/// oynanan kadroyu sınayan testler gerçek sözlüğü verir.
/// </summary>
internal static class MatchTestExtensions
{
    public static void Complete(this Match match, Guid actorId, DateTimeOffset now) =>
        match.Complete(actorId, match.Participations.ToDictionary(p => p.PlayerId, _ => Position.Midfielder), now);
}
