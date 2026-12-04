namespace Halisaha.Web.Tests.TestDoubles;

/// <summary>Sabit "şu an" ve İstanbul saat dilimi: maç saatleri testte kullanıcının göreceği gibi çıkar.</summary>
public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();

    public override TimeZoneInfo LocalTimeZone => Istanbul;
}
