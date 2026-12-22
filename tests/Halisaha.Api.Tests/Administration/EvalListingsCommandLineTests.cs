using System.Globalization;
using System.Text.Json;
using Halisaha.Api.Administration;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Application.Abstractions.Listings;
using Halisaha.Infrastructure.Listings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.Tests.Administration;

/// <summary>
/// Altın set komutu (Dilim 19): sahte modelle ölçümün hesabı ve çıktısı; repodaki setin kendisi geçerli mi. Gerçek modelle ölçüm
/// CI'da değil, Berat'ın bilgisayarında koşar.
/// </summary>
public sealed class EvalListingsCommandLineTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"golden-{Guid.NewGuid():N}.json");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public async Task Accuracy_IsCountedPerField_AndPerListing()
    {
        await File.WriteAllTextAsync(_path, """
            {"now":"2030-06-13T13:00:00+03:00",
             "venues":[{"id":1,"name":"Kartal Arena","districtId":101,"provinceId":34}],
             "cases":[
               {"text":"Yarın 21:00 Kartal Arena'da 7'ye 7 karma, 3 kişi eksik",
                "expected":{"venueId":1,"date":"2030-06-14","time":"21:00","type":"Mixed","teamSize":7,"guests":10}},
               {"text":"Cuma 20:00 6'ya 6",
                "expected":{"venueId":null,"date":"2030-06-14","time":"20:00","type":null,"teamSize":5,"guests":null}}]}
            """);
        var parser = new ScriptedParser(text => text.StartsWith("Yarın", StringComparison.Ordinal)
            ? new ListingExtraction(
                Date: new("2030-06-14", "Yarın"), Time: new("21:00", "21:00"), Venue: new("Kartal Arena", "Kartal Arena'da"),
                Type: new("mixed", "karma"), TeamSize: new("7", "7'ye 7"), MissingCount: new("3", "3 kişi eksik"))
            : new ListingExtraction(Date: new("2030-06-14", "Cuma"), Time: new("20:00", "20:00"), TeamSize: new("6", "6'ya 6")));
        using var output = new StringWriter(CultureInfo.InvariantCulture);

        var code = await EvalListingsCommandLine.RunAsync(Services(parser), _path, output, TimeSpan.Zero);

        Assert.Equal(EvalListingsCommandLine.Success, code);
        var text = output.ToString();
        Assert.Contains("#1 tam", text, StringComparison.Ordinal);
        Assert.Contains("#2 teamSize: beklenen 5, gelen 6", text, StringComparison.Ordinal);
        Assert.Contains("teamSize  1/2  %50", text, StringComparison.Ordinal);
        Assert.Contains("date      2/2  %100", text, StringComparison.Ordinal);
        Assert.Contains("Tam doğru ilan 1/2  %50", text, StringComparison.Ordinal);
        Assert.Equal(new DateOnly(2030, 6, 13), parser.Today); // setin kendi "bugün"ü, makinenin değil (2030: bugünle karışmasın)
    }

    [Fact]
    public void TheShippedSettings_StayInsideTheProvidersLimits() // günde 100 istek, dakikada 10 istek
    {
        using var factory = TestApp.Create(TestApp.UnusedConnectionString);

        var ai = factory.Services.GetRequiredService<IOptions<ListingParsingOptions>>().Value;

        Assert.Equal("openai/gpt-oss-120b", ai.Model); // llama-3.3-70b-versatile kapandı: anahtar olsa da cevap vermez
        Assert.InRange(ai.DailyLimit, 1, 99);
        Assert.True(EvalListingsCommandLine.Pause > TimeSpan.FromSeconds(6));
    }

    [Fact]
    public async Task WithoutAModel_ItStops_WithCode2()
    {
        await File.WriteAllTextAsync(_path, """
            {"now":"2026-12-10T13:00:00+03:00","venues":[],
             "cases":[{"text":"maç","expected":{"venueId":null,"date":null,"time":null,"type":null,"teamSize":null,"guests":null}}]}
            """);
        using var output = new StringWriter(CultureInfo.InvariantCulture);

        var code = await EvalListingsCommandLine.RunAsync(Services(new ScriptedParser(_ => throw new ListingParserUnavailableException("no key"))), _path, output, TimeSpan.Zero);

        Assert.Equal(EvalListingsCommandLine.MissingModel, code);
        Assert.Contains("model kullanılamıyor", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMissingFile_IsAFailure_NotACrash()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);

        var code = await EvalListingsCommandLine.RunAsync(Services(new ScriptedParser(_ => new())), _path, output, TimeSpan.Zero);

        Assert.Equal(EvalListingsCommandLine.Failed, code);
    }

    [Fact]
    public void ARelativePath_IsFoundAboveTheProjectFolder()
    {
        // dotnet run süreci src/Halisaha.Api'de başlatır; komut repo kökünden yazılır.
        var found = EvalListingsCommandLine.Locate(
            Path.Combine("docs", "ai", "listing-golden-set.json"), Path.Combine(RepoRoot(), "src", "Halisaha.Api"));

        Assert.Equal(Path.Combine(RepoRoot(), "docs", "ai", "listing-golden-set.json"), found);
    }

    [Fact]
    public void TheGoldenSetInTheRepo_IsValid()
    {
        var path = Path.Combine(RepoRoot(), "docs", "ai", "listing-golden-set.json");
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var root = json.RootElement;
        var now = root.GetProperty("now").GetDateTimeOffset();
        var venueIds = root.GetProperty("venues").EnumerateArray().Select(v => v.GetProperty("id").GetInt32()).ToHashSet();
        var cases = root.GetProperty("cases").EnumerateArray().ToList();

        Assert.True(cases.Count >= 20);
        foreach (var item in cases)
        {
            var expected = item.GetProperty("expected");
            Assert.Equal(["date", "guests", "teamSize", "time", "type", "venueId"], expected.EnumerateObject().Select(p => p.Name).Order());
            if (expected.GetProperty("venueId").ValueKind == JsonValueKind.Number)
            {
                Assert.Contains(expected.GetProperty("venueId").GetInt32(), venueIds);
            }

            if (expected.GetProperty("date").GetString() is { } date)
            {
                var day = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                Assert.InRange(day, DateOnly.FromDateTime(now.DateTime), DateOnly.FromDateTime(now.DateTime).AddDays(30));
            }

            if (expected.GetProperty("type").GetString() is { } type)
            {
                Assert.Contains(type, new[] { "Mixed", "WithOpponent" });
            }

            Assert.DoesNotMatch(@"\d{3}\s?\d{3}\s?\d{2}\s?\d{2}", item.GetProperty("text").GetString()!.Replace("0532 111 22 33", "", StringComparison.Ordinal)); // tek bilinçli telefon örneği
        }
    }

    private static ServiceProvider Services(IListingParser parser)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => parser);
        return services.BuildServiceProvider();
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Halisaha.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private sealed class ScriptedParser(Func<string, ListingExtraction> answer) : IListingParser
    {
        public DateOnly Today { get; private set; }

        public Task<ListingExtraction> ParseAsync(ListingParseInput input, CancellationToken cancellationToken)
        {
            Today = input.Today;
            return Task.FromResult(answer(input.MaskedText));
        }
    }
}
