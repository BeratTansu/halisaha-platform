namespace Halisaha.Domain.Entities;

/// <summary>
/// Arkadaşlık davet bağlantısı (Dilim 26, A3): çok kullanımlık, 7 gün, sahibi iptal eder, yenisi eskisini geçersiz kılar.
/// Bağlantının gizli anahtarı burada saklanmaz: bağlantıdaki belirteç bu satırın Id'sinden sunucu anahtarıyla üretilir ve
/// çözülür (Infrastructure). Veritabanını okuyan biri bağlantı adresi elde edemez.
/// </summary>
public class FriendLink
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Sahibi iptal ettiği ya da yenisini açtığı an.</summary>
    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Bu bağlantıyla kurulan arkadaşlık sayısı (sahibine "2 kişi katıldı").</summary>
    public int JoinedCount { get; private set; }

    private FriendLink() { } // EF Core

    public FriendLink(Guid ownerId, DateTimeOffset now)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner is required.", nameof(ownerId));
        }

        Id = Guid.NewGuid();
        OwnerId = ownerId;
        CreatedAt = now;
        ExpiresAt = now + Lifetime;
    }

    public bool IsActiveAt(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;

    /// <summary>Tekrar çağrılabilir: ilk iptal anı kalır.</summary>
    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;

    internal void CountJoin() => JoinedCount++;
}
