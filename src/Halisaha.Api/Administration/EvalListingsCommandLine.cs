using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Halisaha.Application.Abstractions.Listings;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Listings;
using Halisaha.Application.Queries.Venues;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Administration;

/// <summary>
/// Altın set ölçümü (Dilim 19, karar 19-11/19-12): <c>dotnet run --project src/Halisaha.Api -- eval-listings docs/ai/listing-golden-set.json</c>.
/// HTTP sunucusu ve veritabanı açılmaz; uygulamanın kendi modeli (<c>Ai:ApiKey</c>, <c>Ai:Model</c>) ve uçla AYNI yol
/// (<see cref="ListingPipeline"/>: maskele → modele sor → kurallar) kullanılır. Setin kendi "bugün"ü ve saha listesi var: sonuç
/// hangi gün koşulursa koşulsun aynı soruyu ölçer. Alan bazında doğruluk, tam doğru ilan oranı ve süreler yazılır; sunumdaki
/// sayı buradan gelir. CI'da koşmaz (gerçek modele gider); günlük tavanı kullanmaz, sağlayıcının kotasını kullanır.
/// </summary>
internal static class EvalListingsCommandLine
{
    public const string Verb = "eval-listings";

    public const int Success = 0;
    public const int Failed = 1;
    public const int MissingModel = 2;

    /// <summary>
    /// İki istek arası (Dilim 28). Sınırlar dakikada 10 istek ve 8.000 token (Groq dokümanı, 22 Aralık 2026). İstek sayısına 7 sn yeterdi;
    /// ama istek başına yaklaşık 1.000 token (tahmin) ile dakikada 8 istek token sınırına dayanır ve ölçüm yarıda 429 alırdı.
    /// </summary>
    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(10);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly string[] Fields = ["venue", "date", "time", "type", "teamSize", "guests"];

    public static async Task<int> RunAsync(IServiceProvider services, string path, TextWriter output, TimeSpan pause)
    {
        GoldenSet set;
        try
        {
            set = JsonSerializer.Deserialize<GoldenSet>(await File.ReadAllTextAsync(Locate(path)), Json)
                ?? throw new JsonException("The file is empty.");
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            await output.WriteLineAsync($"Golden set could not be read: {exception.Message}");
            return Failed;
        }

        var venues = set.Venues.Select(v => new VenueResult(
            v.Id, v.Name, "", 0, 0, true, new LocationSummary(v.DistrictId, ""), new LocationSummary(v.ProvinceId, ""))).ToList();
        var correct = Fields.ToDictionary(f => f, _ => 0);
        var exact = 0;
        var durations = new List<long>();

        await using var scope = services.CreateAsyncScope();
        var parser = scope.ServiceProvider.GetRequiredService<IListingParser>();
        await output.WriteLineAsync($"{set.Cases.Count} ilan, bugün {set.Now:yyyy-MM-dd HH:mm zzz}");

        for (var i = 0; i < set.Cases.Count; i++)
        {
            var item = set.Cases[i];
            if (i > 0 && pause > TimeSpan.Zero)
            {
                await Task.Delay(pause); // sağlayıcının dakikalık sınırları
            }

            ListingParseResult result;
            var watch = Stopwatch.StartNew();
            try
            {
                result = await ListingPipeline.RunAsync(parser, item.Text, set.Now, venues, CancellationToken.None);
            }
            catch (ListingParserUnavailableException exception)
            {
                await output.WriteLineAsync($"#{i + 1}: model kullanılamıyor ({exception.Message}). Ölçüm durdu.");
                return i == 0 ? MissingModel : Failed;
            }

            durations.Add(watch.ElapsedMilliseconds);
            var got = Actual(result);
            var wrong = Fields.Where(f => !Equals(got[f], Expected(item.Expected)[f])).ToList();
            foreach (var field in Fields.Except(wrong))
            {
                correct[field]++;
            }

            exact += wrong.Count == 0 ? 1 : 0;
            await output.WriteLineAsync(wrong.Count == 0
                ? $"#{i + 1} tam ({watch.ElapsedMilliseconds} ms)"
                : $"#{i + 1} {string.Join(", ", wrong.Select(f => $"{f}: beklenen {Show(Expected(item.Expected)[f])}, gelen {Show(got[f])}"))} ({watch.ElapsedMilliseconds} ms)");
        }

        var total = set.Cases.Count;
        await output.WriteLineAsync();
        foreach (var field in Fields)
        {
            await output.WriteLineAsync($"{field,-9} {correct[field]}/{total}  %{Percent(correct[field], total)}");
        }

        durations.Sort();
        await output.WriteLineAsync($"Tam doğru ilan {exact}/{total}  %{Percent(exact, total)}");
        if (durations.Count > 0)
        {
            await output.WriteLineAsync($"Süre: ortanca {durations[durations.Count / 2]} ms, en uzun {durations[^1]} ms");
        }

        return Success;
    }

    /// <summary>
    /// <c>dotnet run</c> süreci proje klasöründe başlatır (launchSettings): repo kökünden verilen göreli yol
    /// (<c>docs/ai/…</c>) bulunamazsa üst klasörlerde aranır.
    /// </summary>
    internal static string Locate(string path, string? currentDirectory = null)
    {
        var start = currentDirectory ?? Environment.CurrentDirectory;
        if (Path.IsPathRooted(path) || File.Exists(Path.Combine(start, path)))
        {
            return Path.Combine(start, path);
        }

        for (var dir = new DirectoryInfo(start).Parent; dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, path);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return path;
    }

    private static string Percent(int part, int total) =>
        total == 0 ? "0" : (100.0 * part / total).ToString("0", CultureInfo.InvariantCulture);

    private static string Show(object? value) => value?.ToString() ?? "boş";

    private static Dictionary<string, object?> Actual(ListingParseResult r) => new()
    {
        ["venue"] = r.Venue?.Id,
        ["date"] = r.Date?.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["time"] = r.Time?.Value.ToString("HH:mm", CultureInfo.InvariantCulture),
        ["type"] = r.Type?.Value.ToString(),
        ["teamSize"] = r.TeamSize?.Value,
        ["guests"] = r.Guests?.Count,
    };

    private static Dictionary<string, object?> Expected(GoldenExpected e) => new()
    {
        ["venue"] = e.VenueId,
        ["date"] = e.Date,
        ["time"] = e.Time,
        ["type"] = e.Type is { } type ? Enum.Parse<MatchType>(type).ToString() : null,
        ["teamSize"] = e.TeamSize,
        ["guests"] = e.Guests,
    };

    internal sealed record GoldenSet(DateTimeOffset Now, List<GoldenVenue> Venues, List<GoldenCase> Cases);

    internal sealed record GoldenVenue(int Id, string Name, int DistrictId, int ProvinceId);

    internal sealed record GoldenCase(string Text, GoldenExpected Expected, string? Note = null);

    internal sealed record GoldenExpected(int? VenueId, string? Date, string? Time, string? Type, int? TeamSize, int? Guests);
}
