using System.Net;
using System.Text.Json;
using Halisaha.Api.Notifications;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Matches;
using Halisaha.Domain.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Haftalık maç uçtan uca (Dilim 35): Ahmet "her hafta" kurar, maçtan iki saat sonra haftayanınki açılır, eski kadroya sorulur, "varım"
/// diyen girer, cevap bekleyenin yeri Ara'da tutulur, bir gün kala hatırlatılır. Maç üç gün sonra başlar; kaça kaç: 2'ye 2.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class WeeklyMatchEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;
    private (Guid Id, string Token) _emre;
    private int _venueId;
    private int _districtId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        _ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        _mert = await _scene.RegisterAsync("Mert", "Kaya");
        _emre = await _scene.RegisterAsync("Emre", "Koç");
        // Kendi ilçesi: aramada yalnızca bu testin maçları görünsün.
        (_venueId, _districtId) = await _scene.QueryAsync(async context =>
        {
            var used = context.Venues.Select(v => v.DistrictId);
            var districtId = await context.Districts.Where(d => !used.Contains(d.Id)).OrderBy(d => d.Id).Select(d => d.Id).FirstAsync();
            var venue = new Venue($"Saha {Guid.NewGuid():N}", "Moda Cd. 1", 40.98, 29.03, districtId);
            context.Venues.Add(venue);
            await context.SaveChangesAsync();
            return (venue.Id, districtId);
        });
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task TheNextWeekOpens_TheOldRosterIsAsked_YesJoins_NoFreesTheSpot()
    {
        var first = await CreateAsync(repeatsWeekly: true);
        await _scene.JoinAsync(first, _ahmet.Token, _mert.Token);
        await _scene.JoinAsync(first, _ahmet.Token, _emre.Token);
        Assert.Equal(0, await OpenAsync(first)); // daha oynanmadı

        await PassTheMatchAsync();
        Assert.Equal(1, await OpenAsync(first));
        Assert.Equal(0, await OpenAsync(first)); // ikinci tur aynı maçı bir daha açmaz

        var next = await NextOfAsync(first);
        using (var old = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{first}", _ahmet.Token)))
        {
            Assert.Equal("""{"repeats":false,"nextOpened":true,"heldSpots":0,"askedMe":false}""", Weekly(old));
        }

        Assert.Equal(["WeeklyOpened"], await NewsAsync(_ahmet.Token, next));
        Assert.Equal(["WeeklyCall"], await NewsAsync(_mert.Token, next));
        using (var asked = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{next}", _mert.Token)))
        {
            Assert.Equal("""{"repeats":true,"nextOpened":false,"heldSpots":2,"askedMe":true}""", Weekly(asked));
            Assert.Equal(3, asked.RootElement.GetProperty("missingPlayers").GetInt32());
        }

        using (var invitations = await ReadOk(await _scene.SendAsync("GET", "/api/me/invitations", _mert.Token)))
        {
            Assert.True(Assert.Single(invitations.RootElement.EnumerateArray()).GetProperty("isWeekly").GetBoolean());
        }

        // Üç yer var, ikisi soruldu: Ara'da bir kişi eksik; gün çipi de (yedi günlük pencereye girince) aynı sayıyı söyler.
        _scene.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal((next, 1, 1), await SearchAsync());

        await AnswerAsync(next, _mert.Token, "accept");
        await AnswerAsync(next, _emre.Token, "reject");

        Assert.Equal(["WeeklyDeclined", "WeeklyOpened"], await NewsAsync(_ahmet.Token, next)); // "varım" bildirilmez
        Assert.Equal((next, 2, 2), await SearchAsync());
        using var roster = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{next}/roster", _ahmet.Token));
        Assert.Equal(["Ahmet Y.", "Mert K."], roster.RootElement.GetProperty("players").EnumerateArray().Select(p => p.GetProperty("displayName").GetString()));
    }

    [Fact]
    public async Task TheHeldSpotsAreReleased48HoursBefore_AndAFullyHeldMatchIsNotInTheSearch()
    {
        var first = await CreateAsync(repeatsWeekly: true);
        await _scene.JoinAsync(first, _ahmet.Token, _mert.Token);
        await _scene.JoinAsync(first, _ahmet.Token, _emre.Token);
        var selin = await _scene.RegisterAsync("Selin", "Ak");
        await _scene.JoinAsync(first, _ahmet.Token, selin.Token);
        await PassTheMatchAsync();
        await OpenAsync(first);
        var next = await NextOfAsync(first);

        Assert.Null(await SearchAsync()); // üç yerin üçü de tutulu
        Assert.Empty(await CandidatesAsync());

        await AnswerAsync(next, _mert.Token, "reject");
        Assert.Equal((2, 1), Assert.Single(await CandidatesAsync())); // üç yerin ikisi tutulu: "Sana uygun" da bir kişi eksik der

        _scene.Clock.Advance(TimeSpan.FromDays(5)); // maça 45 saat
        Assert.Equal((next, 3, 3), await SearchAsync());
        Assert.Equal((0, 1), Assert.Single(await CandidatesAsync()));
    }

    [Fact]
    public async Task MissingOneWeekStillGetsAsked_MissingTwoDoesNot_AndTheRemovedAreNot()
    {
        var first = await CreateAsync(repeatsWeekly: true);
        await _scene.JoinAsync(first, _ahmet.Token, _mert.Token);
        await _scene.JoinAsync(first, _ahmet.Token, _emre.Token);
        await PassTheMatchAsync();
        await OpenAsync(first);
        var second = await NextOfAsync(first);
        await AnswerAsync(second, _mert.Token, "reject");
        await AnswerAsync(second, _emre.Token, "accept");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", $"/api/matches/{second}/participants/{_emre.Id}", _ahmet.Token)).StatusCode);

        _scene.Clock.Advance(TimeSpan.FromDays(7));
        await OpenAsync(second);
        var third = await NextOfAsync(second);
        Assert.Equal(["WeeklyCall"], await NewsAsync(_mert.Token, third));
        Assert.Empty(await NewsAsync(_emre.Token, third));

        _scene.Clock.Advance(TimeSpan.FromDays(7));
        await OpenAsync(third);
        Assert.Empty(await NewsAsync(_mert.Token, await NextOfAsync(third)));
    }

    [Fact]
    public async Task ABlockedPlayerIsNotAsked()
    {
        var first = await CreateAsync(repeatsWeekly: true);
        await _scene.JoinAsync(first, _ahmet.Token, _mert.Token);
        await _scene.JoinAsync(first, _ahmet.Token, _emre.Token);
        await _scene.QueryAsync(async context =>
            await context.Database.ExecuteSqlAsync($"INSERT INTO \"UserBlocks\" (\"BlockerId\", \"BlockedId\", \"CreatedAt\") VALUES ({_mert.Id}, {_ahmet.Id}, now())"));
        await PassTheMatchAsync();

        await OpenAsync(first);

        var next = await NextOfAsync(first);
        Assert.Empty(await NewsAsync(_mert.Token, next));
        Assert.Equal(["WeeklyCall"], await NewsAsync(_emre.Token, next));
    }

    [Fact]
    public async Task AClosedVenueStopsTheSeriesAndTellsTheOrganizer_ASuspendedOrganizerStopsItSilently()
    {
        var closed = await CreateAsync(repeatsWeekly: true);
        await PassTheMatchAsync();
        await _scene.QueryAsync(context => context.Venues.Where(v => v.Id == _venueId).ExecuteUpdateAsync(s => s.SetProperty(v => v.IsActive, false)));

        Assert.Equal(0, await OpenAsync(closed));
        Assert.Equal(["WeeklyStopped"], await NewsAsync(_ahmet.Token, closed));
        Assert.False(await RepeatsAsync(closed));

        await _scene.QueryAsync(context => context.Venues.Where(v => v.Id == _venueId).ExecuteUpdateAsync(s => s.SetProperty(v => v.IsActive, true)));
        var suspended = await CreateAsync(repeatsWeekly: true);
        await PassTheMatchAsync();
        await _scene.QueryAsync(context => context.PlayerProfiles.Where(p => p.UserId == _ahmet.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.SuspendedAt, _scene.Clock.GetUtcNow())));

        Assert.Equal(0, await OpenAsync(suspended));
        Assert.False(await RepeatsAsync(suspended));
        Assert.Empty(await NewsAsync(_ahmet.Token, suspended));
    }

    [Fact]
    public async Task OneRunOpensEveryDueMatch()
    {
        var (one, two) = (await CreateAsync(repeatsWeekly: true), await CreateAsync(repeatsWeekly: true));
        await PassTheMatchAsync();

        await RunAsync<OpenWeeklyMatchesHandler>(h => h.HandleAsync(CancellationToken.None));

        Assert.NotEqual(await NextOfAsync(one), await NextOfAsync(two));
    }

    [Fact]
    public async Task TwoCopiesOfTheJobOpenOnlyOneMatch()
    {
        var first = await CreateAsync(repeatsWeekly: true);
        await _scene.JoinAsync(first, _ahmet.Token, _mert.Token);
        await PassTheMatchAsync();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RunAsync<OpenWeeklyMatchesHandler>(h => h.HandleAsync(CancellationToken.None))));

        Assert.Equal(1, await _scene.QueryAsync(context => context.Matches.CountAsync(m => m.PreviousMatchId == first)));
        Assert.Equal(["WeeklyCall"], await NewsAsync(_mert.Token, await NextOfAsync(first)));
    }

    [Fact]
    public async Task OneDayBefore_TheRosterIsRemindedOnce_AndTheUnansweredAreAskedAgain()
    {
        var first = await CreateAsync(repeatsWeekly: true);
        await _scene.JoinAsync(first, _ahmet.Token, _mert.Token);
        await _scene.JoinAsync(first, _ahmet.Token, _emre.Token);
        await PassTheMatchAsync();
        await OpenAsync(first);
        var next = await NextOfAsync(first);
        await AnswerAsync(next, _mert.Token, "accept");

        await RemindAsync();
        Assert.DoesNotContain("MatchReminder", await NewsAsync(_mert.Token, next));

        _scene.Clock.Advance(TimeSpan.FromDays(6)); // maça 21 saat
        await RemindAsync();
        await RemindAsync();

        Assert.Equal(["MatchReminder", "WeeklyCall"], await NewsAsync(_mert.Token, next));
        Assert.Equal(["MatchReminder", "WeeklyOpened"], await NewsAsync(_ahmet.Token, next));
        Assert.Equal(["WeeklyCall", "WeeklyCallReminder"], await NewsAsync(_emre.Token, next));
    }

    [Fact]
    public async Task TheSwitch_OnlyTheOrganizer_AndNotAfterTheNextMatchOpened()
    {
        var match = await CreateAsync(repeatsWeekly: false);
        Assert.Equal(HttpStatusCode.NoContent, (await SwitchAsync(match, _ahmet.Token, new { enabled = true })).StatusCode);
        Assert.True(await RepeatsAsync(match));
        Assert.Equal(HttpStatusCode.NoContent, (await SwitchAsync(match, _ahmet.Token, new { enabled = false })).StatusCode);
        Assert.False(await RepeatsAsync(match));
        Assert.Equal(HttpStatusCode.NoContent, (await SwitchAsync(match, _ahmet.Token, new { enabled = true })).StatusCode);

        await MatchScenario.AssertProblemAsync(await SwitchAsync(match, _ahmet.Token, new { }), HttpStatusCode.BadRequest, "validation.failed");
        await MatchScenario.AssertProblemAsync(await SwitchAsync(match, null, new { enabled = true }), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(await SwitchAsync(match, _mert.Token, new { enabled = false }), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(await SwitchAsync(Guid.NewGuid(), _ahmet.Token, new { enabled = false }), HttpStatusCode.NotFound, "match.not_found");

        await PassTheMatchAsync();
        await OpenAsync(match);
        await MatchScenario.AssertProblemAsync(await SwitchAsync(match, _ahmet.Token, new { enabled = false }), HttpStatusCode.Conflict, "match.next_week_opened");
    }

    [Fact]
    public async Task AClientCannotPretendToBeTheWeeklyQuestion()
    {
        var match = await CreateAsync(repeatsWeekly: false);

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{match}/applications?source=Weekly", _mert.Token), HttpStatusCode.BadRequest, "request.source_reserved");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{match}/invitations", _ahmet.Token, new { playerId = _mert.Id, source = "Weekly" }),
            HttpStatusCode.BadRequest, "validation.failed");
    }

    [Fact]
    public void TheScheduleJob_RunsByDefault_AndTheTestHostTurnsItOff()
    {
        using var enabled = fixture.CreateFactory(builder => builder.UseSetting(MatchScheduleService.EnabledSetting, "true"));

        Assert.Contains(enabled.Services.GetServices<IHostedService>(), service => service is MatchScheduleService);
        Assert.DoesNotContain(fixture.Factory.Services.GetServices<IHostedService>(), service => service is MatchScheduleService);
    }

    // ---- Yardımcılar ----

    private async Task<Guid> CreateAsync(bool repeatsWeekly)
    {
        using var json = await ReadOk(await _scene.SendAsync("POST", "/api/matches", _ahmet.Token, new
        {
            venueId = _venueId, type = "Mixed", startsAt = _scene.Clock.GetUtcNow().AddDays(3), teamSize = 2, repeatsWeekly,
        }), HttpStatusCode.Created);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private Task PassTheMatchAsync()
    {
        _scene.Clock.Advance(TimeSpan.FromDays(3) + TimeSpan.FromHours(3));
        return Task.CompletedTask;
    }

    /// <returns>Bu maçtan açılan yeni maç sayısı: veritabanı paylaşılıyor, handler'ın sayısı başkalarınınkini de içerebilir.</returns>
    private async Task<int> OpenAsync(Guid matchId)
    {
        var before = await CountNextAsync(matchId);
        await RunAsync<OpenWeeklyMatchesHandler>(h => h.HandleAsync(CancellationToken.None));
        return await CountNextAsync(matchId) - before;
    }

    private Task<int> CountNextAsync(Guid matchId) => _scene.QueryAsync(context => context.Matches.CountAsync(m => m.PreviousMatchId == matchId));

    private Task RemindAsync() => RunAsync<SendMatchRemindersHandler>(h => h.HandleAsync(CancellationToken.None));

    private async Task RunAsync<THandler>(Func<THandler, Task<int>> run)
        where THandler : notnull
    {
        await using var scope = _scene.Services.CreateAsyncScope();
        await run(scope.ServiceProvider.GetRequiredService<THandler>());
    }

    private Task<Guid> NextOfAsync(Guid matchId) =>
        _scene.QueryAsync(context => context.Matches.Where(m => m.PreviousMatchId == matchId).Select(m => m.Id).SingleAsync());

    private Task<bool> RepeatsAsync(Guid matchId) =>
        _scene.QueryAsync(context => context.Matches.Where(m => m.Id == matchId).Select(m => m.RepeatsWeekly).SingleAsync());

    private Task<HttpResponseMessage> SwitchAsync(Guid matchId, string? token, object body) =>
        _scene.SendAsync("PUT", $"/api/matches/{matchId}/weekly", token, body);

    private async Task AnswerAsync(Guid matchId, string token, string answer)
    {
        using var json = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{matchId}", token));
        var requestId = json.RootElement.GetProperty("viewer").GetProperty("requestId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{matchId}/requests/{requestId}/{answer}", token)).StatusCode);
    }

    /// <summary>Bu maçla ilgili bildirim türleri, ada göre sıralı.</summary>
    private async Task<List<string?>> NewsAsync(string token, Guid matchId)
    {
        using var json = await ReadOk(await _scene.SendAsync("GET", "/api/me/notifications", token));
        return [.. json.RootElement.EnumerateArray()
            .Where(n => n.GetProperty("matchId").ValueKind == JsonValueKind.String && n.GetProperty("matchId").GetGuid() == matchId)
            .Select(n => n.GetProperty("type").GetString()).Order(StringComparer.Ordinal)];
    }

    /// <returns>İlçedeki tek maç: kimliği, karttaki eksik ve gün çiplerinin toplamı; maç yoksa <c>null</c>.</returns>
    private async Task<(Guid, int, int)?> SearchAsync()
    {
        using var json = await ReadOk(await _scene.SendAsync("POST", "/api/matches/search", _ahmet.Token, new { districtId = _districtId }));
        var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
        return items.Count == 0
            ? null
            : (Assert.Single(items).GetProperty("id").GetGuid(), items[0].GetProperty("missingPlayers").GetInt32(),
                json.RootElement.GetProperty("days").EnumerateArray().Sum(d => d.GetProperty("missingPlayers").GetInt32()));
    }

    /// <returns>Bu testin sahasında tanımadığı birine önerilebilecek maçlar: tutulan yer ve kadrodaki kişi sayısı.</returns>
    private async Task<List<(int Held, int Roster)>> CandidatesAsync()
    {
        var provinceId = await _scene.QueryAsync(context => context.Districts.Where(d => d.Id == _districtId).Select(d => d.ProvinceId).SingleAsync());
        await using var scope = _scene.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<ISuggestionQueries>()
            .ListCandidatesAsync(Guid.NewGuid(), provinceId, _scene.Clock.GetUtcNow(), 500, CancellationToken.None);
        return [.. rows.Where(r => r.VenueId == _venueId).Select(r => (r.HeldSpots, r.RosterIds.Count))];
    }

    private static string Weekly(JsonDocument match) => match.RootElement.GetProperty("weekly").GetRawText();

    private static async Task<JsonDocument> ReadOk(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.Equal(expected, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
