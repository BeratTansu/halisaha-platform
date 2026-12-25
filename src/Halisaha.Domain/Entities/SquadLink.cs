namespace Halisaha.Domain.Entities;

/// <summary>
/// Takımın davet bağlantısı (Karar 42-3), arkadaşlık bağlantısıyla aynı kalıp: çok kullanımlık, 7 gün, yönetici iptal eder, yenisi
/// eskisini geçersiz kılar. Adresteki belirteç saklanmaz, bu satırın Id'sinden sunucu anahtarıyla üretilir.
/// </summary>
public class SquadLink
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public Guid Id { get; private set; }
    public Guid SquadId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public int JoinedCount { get; private set; }

    private SquadLink() { } // EF Core

    public SquadLink(Guid squadId, DateTimeOffset now) =>
        (Id, SquadId, CreatedAt, ExpiresAt) = (Guid.NewGuid(), squadId, now, now + Lifetime);

    public bool IsActiveAt(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;

    internal void CountJoin() => JoinedCount++;
}
