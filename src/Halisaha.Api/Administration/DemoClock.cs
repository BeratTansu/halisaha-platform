namespace Halisaha.Api.Administration;

/// <summary>
/// <c>seed-demo</c>'nun saati (Dilim 31): geçmişteki maçları uygulamanın kendi kurallarıyla kurmak için ileri geri alınır. Yalnızca o
/// komut çalışırken ve yalnızca Development'ta kaydedilir (Program.cs); sunucu her zaman gerçek saati kullanır.
/// </summary>
internal sealed class DemoClock : TimeProvider
{
    private DateTimeOffset? _at;

    public override DateTimeOffset GetUtcNow() => _at ?? System.GetUtcNow();

    public void Set(DateTimeOffset at) => _at = at.ToUniversalTime();

    /// <summary>Gerçek saate döner.</summary>
    public void Reset() => _at = null;
}
