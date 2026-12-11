using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Entities;

/// <summary>
/// One attribute in a rating (Dilim 22, N22-4): the value the rater left (1–5) and whether he moved it from the general score it
/// started at. Owned by <see cref="Rating"/> and immutable like it. "Changed" is kept so Dilim 24 can weigh a value someone
/// thought about more than one he left as it came; how much is decided there, from the data.
/// </summary>
public sealed class RatingAttribute
{
    public PlayerAttribute Attribute { get; private set; }

    public int Value { get; private set; }

    public bool Changed { get; private set; }

    private RatingAttribute() { } // EF Core

    internal RatingAttribute(PlayerAttribute attribute, int value, bool changed) => (Attribute, Value, Changed) = (attribute, value, changed);
}
