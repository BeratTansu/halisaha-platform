using System.Net;
using System.Text;
using System.Text.Json;
using Halisaha.Application.Abstractions.Listings;
using Halisaha.Infrastructure.Listings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Tests.Listings;

/// <summary>
/// Groq çağrısı sahte HTTP ile (karar 19-11): CI gerçek modele hiç gitmez. İsteğin şekli, cevabın okunması ve her hatanın
/// tek tür "model yok"a (handler'da 503) dönmesi. Log'da ilan metni yok.
/// </summary>
public class GroqListingParserTests
{
    private static readonly ListingParseInput Input = new("Yarın 21:00 Kartal Arena'da 7'ye 7, [AD] geliyor", new DateOnly(2026, 12, 10));

    private readonly ListLogger _logger = new();

    [Fact]
    public async Task TheRequest_HasTheKeyModelJsonModeTodayAndTheMaskedText()
    {
        var handler = new StubHandler(_ => Ok("""{"date": null}"""));

        await Parser(handler).ParseAsync(Input, CancellationToken.None);

        var request = handler.Requests.Single();
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.groq.test/openai/v1/chat/completions", request.Uri);
        Assert.Equal("Bearer test-key", request.Authorization);
        using var body = JsonDocument.Parse(request.Body);
        var root = body.RootElement;
        Assert.Equal("test-model", root.GetProperty("model").GetString());
        Assert.Equal(0, root.GetProperty("temperature").GetInt32());
        Assert.Equal(1000, root.GetProperty("max_completion_tokens").GetInt32());
        Assert.False(root.TryGetProperty("max_tokens", out _)); // eski ad
        Assert.Equal("low", root.GetProperty("reasoning_effort").GetString());
        Assert.Equal("json_object", root.GetProperty("response_format").GetProperty("type").GetString());
        var user = root.GetProperty("messages")[1].GetProperty("content").GetString()!;
        Assert.Contains("TODAY: 2026-12-10 (Perşembe)", user, StringComparison.Ordinal);
        Assert.Contains(Input.MaskedText, user, StringComparison.Ordinal);
        Assert.Contains("JSON", root.GetProperty("messages")[0].GetProperty("content").GetString(), StringComparison.Ordinal); // JSON modu şartı
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")] // ortam değişkeniyle boşaltma: Ai__ReasoningEffort=
    public async Task AModelWithoutReasoning_GetsNoReasoningField(string? effort)
    {
        var handler = new StubHandler(_ => Ok("""{"date": null}"""));

        await Parser(handler, reasoningEffort: effort).ParseAsync(Input, CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Requests.Single().Body);
        Assert.False(body.RootElement.TryGetProperty("reasoning_effort", out _));
    }

    [Fact]
    public async Task TheAnswer_IsReadFieldByField_NumbersAsText_AndOddFieldsIgnored()
    {
        const string content = """
            {"date": {"value": "2026-12-11", "evidence": "Yarın"},
             "time": {"value": "21:00", "evidence": "21:00"},
             "venue": {"value": "Kartal Arena", "evidence": "Kartal Arena'da"},
             "type": null,
             "teamSize": {"value": 7, "evidence": "7'ye 7"},
             "guestCount": "2",
             "missingCount": {"value": null, "evidence": "x"}}
            """;

        var result = await Parser(new StubHandler(_ => Ok(content))).ParseAsync(Input, CancellationToken.None);

        Assert.Equal(new ExtractedValue("2026-12-11", "Yarın"), result.Date);
        Assert.Equal(new ExtractedValue("21:00", "21:00"), result.Time);
        Assert.Equal(new ExtractedValue("Kartal Arena", "Kartal Arena'da"), result.Venue);
        Assert.Null(result.Type);
        Assert.Equal(new ExtractedValue("7", "7'ye 7"), result.TeamSize);
        Assert.Null(result.GuestCount); // nesne değil
        Assert.Null(result.MissingCount); // değeri yok
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task AnErrorStatus_MeansUnavailable(HttpStatusCode status)
    {
        var parser = Parser(new StubHandler(_ => new HttpResponseMessage(status)));

        await Assert.ThrowsAsync<ListingParserUnavailableException>(() => parser.ParseAsync(Input, CancellationToken.None));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    public async Task ABrokenAnswer_MeansUnavailable(string content)
    {
        var parser = Parser(new StubHandler(_ => Ok(content)));

        await Assert.ThrowsAsync<ListingParserUnavailableException>(() => parser.ParseAsync(Input, CancellationToken.None));
    }

    [Fact]
    public async Task AnAnswerWithoutChoices_MeansUnavailable()
    {
        var parser = Parser(new StubHandler(_ => Json("""{"choices": []}""")));

        await Assert.ThrowsAsync<ListingParserUnavailableException>(() => parser.ParseAsync(Input, CancellationToken.None));
    }

    [Fact]
    public async Task ANetworkError_MeansUnavailable()
    {
        var parser = Parser(new StubHandler(_ => throw new HttpRequestException("connection refused")));

        await Assert.ThrowsAsync<ListingParserUnavailableException>(() => parser.ParseAsync(Input, CancellationToken.None));
    }

    [Fact]
    public async Task ASlowModel_TimesOut_AsUnavailable()
    {
        var parser = Parser(new StubHandler(async (_, token) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return Ok("{}");
        }), timeoutSeconds: 1);

        var started = DateTime.UtcNow;
        await Assert.ThrowsAsync<ListingParserUnavailableException>(() => parser.ParseAsync(Input, CancellationToken.None));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task WhenTheCallerCancels_ItIsACancellation_NotAnOutage()
    {
        using var cancel = new CancellationTokenSource();
        var parser = Parser(new StubHandler(async (_, token) =>
        {
            await cancel.CancelAsync();
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return Ok("{}");
        }));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => parser.ParseAsync(Input, cancel.Token));
    }

    [Fact]
    public async Task TheLog_HasTimingAndTokens_ButNoText()
    {
        await Parser(new StubHandler(_ => Ok("""{"venue": {"value": "Kartal Arena", "evidence": "Kartal Arena'da"}}"""))).ParseAsync(Input, CancellationToken.None);

        var line = Assert.Single(_logger.Messages);
        Assert.Contains("tokens in 120, out 35", line, StringComparison.Ordinal);
        Assert.DoesNotContain("Kartal", line, StringComparison.Ordinal);
    }

    private GroqListingParser Parser(StubHandler handler, int timeoutSeconds = 8, string? reasoningEffort = "low") => new(
        new HttpClient(handler) { BaseAddress = new Uri("https://api.groq.test/openai/v1/") },
        Options.Create(new ListingParsingOptions { ApiKey = "test-key", Model = "test-model", TimeoutSeconds = timeoutSeconds, ReasoningEffort = reasoningEffort }),
        _logger);

    private static HttpResponseMessage Ok(string content) => Json(JsonSerializer.Serialize(new
    {
        choices = new[] { new { message = new { role = "assistant", content } } },
        usage = new { prompt_tokens = 120, completion_tokens = 35 },
    }));

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed record SentRequest(HttpMethod Method, string Uri, string? Authorization, string Body);

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer)
            : this((request, _) => Task.FromResult(answer(request)))
        {
        }

        public List<SentRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new SentRequest(
                request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(),
                request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            return await answer(request, cancellationToken);
        }
    }

    private sealed class ListLogger : ILogger<GroqListingParser>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
