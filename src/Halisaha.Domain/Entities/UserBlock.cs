namespace Halisaha.Domain.Entities;

/// <summary>
/// Engel (Dilim 26, A7): <see cref="BlockerId"/>, <see cref="BlockedId"/>'yi engelledi. Tek yönlü kayıt, iki yönlü etki
/// (B4: iki taraf da birbirine istek atamaz, davet edemez, listelerde görmez). Engellenene hiçbir yerde söylenmez. Engel
/// kalkınca satır silinir.
/// </summary>
public class UserBlock
{
    public Guid BlockerId { get; private set; }
    public Guid BlockedId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private UserBlock() { } // EF Core

    internal UserBlock(Guid blockerId, Guid blockedId, DateTimeOffset now)
    {
        if (blockerId == Guid.Empty || blockedId == Guid.Empty || blockerId == blockedId)
        {
            throw new ArgumentException("A block needs two different players.");
        }

        BlockerId = blockerId;
        BlockedId = blockedId;
        CreatedAt = now;
    }
}
