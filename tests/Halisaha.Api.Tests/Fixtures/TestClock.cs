namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// İleri alınabilen saat (Dilim 9). API'den açılan maç gelecekte olmak zorunda; tamamlama, yoklama ve puan ise
/// başladıktan sonra. Test gerçek "şimdi"den başlar ve saati ileri alır. JWT doğrulaması gerçek saati kullanır;
/// token'ları saati ileri almadan önce almak yeterli (60 dk geçerli). Tam saniyeden başlar: PostgreSQL zamanı
/// mikrosaniye hassasiyetinde saklar, .NET 100 ns tutar; kesilmemiş bir "şimdi" geri okununca son hanesi kaybolur
/// (ölçüldü: ...15.0525577 yazıldı, ...15.0525570 okundu).
/// </summary>
public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
