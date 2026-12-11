namespace Halisaha.Domain.Entities;

/// <summary>
/// One player's score for another after a completed match. Immutable: there is no method that changes it.
/// Created only through <see cref="Rules.RatingPolicy"/>. Never deleted; statistics count it only while
/// both sides are still marked Present, so a corrected attendance fixes averages without losing data.
/// </summary>
public class Rating
{
    private readonly List<RatingAttribute> _attributes = [];

    public Guid Id { get; private set; }
    public Guid MatchId { get; private set; }
    public Guid RaterId { get; private set; }
    public Guid RateeId { get; private set; }
    public int Score { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Dilim 22 (N22-4): the attributes of the player in this match. Empty for matches completed before Dilim 22 (no played
    /// lineup, so no way to know whether he was in goal); otherwise exactly <see cref="Rules.RatingAttributes.Expected"/>.
    /// </summary>
    public IReadOnlyList<RatingAttribute> Attributes => _attributes;

    private Rating() { } // EF Core

    internal Rating(Guid matchId, Guid raterId, Guid rateeId, int score, IEnumerable<RatingAttribute> attributes, DateTimeOffset now)
    {
        _attributes.AddRange(attributes);
        Id = Guid.NewGuid();
        MatchId = matchId;
        RaterId = raterId;
        RateeId = rateeId;
        Score = score;
        CreatedAt = now;
    }
}
