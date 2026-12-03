namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// İleri alınabilen saat (Dilim 9). API'den açılan maç gelecekte olmak zorunda; tamamlama, yoklama ve puan ise
/// başladıktan sonra. Test gerçek "şimdi"den başlar ve saati ileri alır. JWT doğrulaması gerçek saati kullanır;
/// token'ları saati ileri almadan önce almak yeterli (60 dk geçerli).
/// </summary>
public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
