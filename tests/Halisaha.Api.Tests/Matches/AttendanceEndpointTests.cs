using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Yoklama uçtan uca (Dilim 9): toplu yazma (hepsi ya da hiçbiri, gerçek PostgreSQL'de geri alma), 48 saatlik pencere,
/// erişim politikası ve G3 (oyuncu yalnızca kendi satırını görür).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AttendanceEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private string _ahmet = null!;
    private (Guid Id, string Token) _mert;
    private (Guid Id, string Token) _emre;
    private (Guid Id, string Token) _can;
    private Guid _ahmetId;
    private Guid _matchId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_ahmetId, _ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        _mert = await _scene.RegisterAsync("Mert", "Kaya");
        _emre = await _scene.RegisterAsync("Emre", "Koç");
        _can = await _scene.RegisterAsync("Can", "Demir");
        _matchId = await _scene.CreateMatchAsync(_ahmet);
        foreach (var player in new[] { _mert, _emre, _can })
        {
            await _scene.JoinAsync(_matchId, _ahmet, player.Token);
        }
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task Anonymous_Is401_OnBothEndpoints()
    {
        await MatchScenario.AssertProblemAsync(await Put(token: null, Entry(_emre.Id, "Present")), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(await Get(token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task Record_Is204_TheOrganizerSeesEveryone_UnlistedCanStaysNotRecorded()
    {
        await CompleteAsync();
        var completedAt = _scene.Clock.GetUtcNow();

        var response = await Put(_ahmet, Entry(_emre.Id, "Present"), Entry(_mert.Id, "Absent"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var sheet = await ReadOk(await Get(_ahmet));
        Assert.Equal(completedAt.AddHours(48), sheet.RootElement.GetProperty("editableUntil").GetDateTimeOffset());
        var players = sheet.RootElement.GetProperty("players").EnumerateArray().ToList();
        Assert.Equal(
            [(_ahmetId, "Ahmet Y.", true, "Present"), (_mert.Id, "Mert K.", false, "Absent"), (_emre.Id, "Emre K.", false, "Present"), (_can.Id, "Can D.", false, "NotRecorded")],
            players.Select(p => (p.GetProperty("playerId").GetGuid(), p.GetProperty("displayName").GetString(), p.GetProperty("isOrganizer").GetBoolean(), p.GetProperty("attendance").GetString())));
        Assert.Equal(
            ["attendance", "displayName", "isOrganizer", "playerId", "position"],
            players[0].EnumerateObject().Select(p => p.Name).Order()); // e-posta, telefon, seviye, tam soyadı yok
    }

    [Fact]
    public async Task APlayerSeesOnlyHisOwnRow_AnOutsiderIs403()
    {
        await CompleteAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await Put(_ahmet, Entry(_mert.Id, "Absent"), Entry(_emre.Id, "Present"))).StatusCode);
        var (_, outsider) = await _scene.RegisterAsync("Selin", "Ak");

        using var emreSheet = await ReadOk(await Get(_emre.Token));

        var only = Assert.Single(emreSheet.RootElement.GetProperty("players").EnumerateArray());
        Assert.Equal((_emre.Id, "Present"), (only.GetProperty("playerId").GetGuid(), only.GetProperty("attendance").GetString()));
        await MatchScenario.AssertProblemAsync(await Get(outsider), HttpStatusCode.Forbidden, "attendance.not_participant");
    }

    [Fact]
    public async Task OneBadRowRollsBackTheWholeList()
    {
        await CompleteAsync();
        var (outsiderId, _) = await _scene.RegisterAsync("Selin", "Ak");

        await MatchScenario.AssertProblemAsync(
            await Put(_ahmet, Entry(_emre.Id, "Present"), Entry(outsiderId, "Absent")), HttpStatusCode.Conflict, "match.not_participant");

        Assert.Equal("NotRecorded", await AttendanceOfAsync(_emre.Id)); // Emre'nin satırı da yazılmadı
    }

    [Fact]
    public async Task Record_ByAPlayer403_OrganizersOwnRow400_NotRecorded400_UnknownValue400_UnknownMatch404()
    {
        await CompleteAsync();

        await MatchScenario.AssertProblemAsync(await Put(_mert.Token, Entry(_emre.Id, "Present")), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(await Put(_ahmet, Entry(_ahmetId, "Absent")), HttpStatusCode.BadRequest, "attendance.cannot_record_organizer");
        await MatchScenario.AssertProblemAsync(await Put(_ahmet, Entry(_emre.Id, "NotRecorded")), HttpStatusCode.BadRequest, "validation.failed");
        await MatchScenario.AssertProblemAsync(await Put(_ahmet, Entry(_emre.Id, "Maybe")), HttpStatusCode.BadRequest, "validation.failed");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", $"/api/matches/{Guid.NewGuid()}/attendance", _ahmet, new { entries = new[] { Entry(_emre.Id, "Present") } }),
            HttpStatusCode.NotFound, "match.not_found");
    }

    [Fact]
    public async Task Record_BeforeCompletion409_After48Hours409_AndTheSheetHasNoWindowBeforeCompletion()
    {
        await MatchScenario.AssertProblemAsync(await Put(_ahmet, Entry(_emre.Id, "Present")), HttpStatusCode.Conflict, "attendance.match_not_completed");
        using (var before = await ReadOk(await Get(_ahmet)))
        {
            Assert.Equal(JsonValueKind.Null, before.RootElement.GetProperty("editableUntil").ValueKind);
        }

        await CompleteAsync();
        _scene.Clock.Advance(TimeSpan.FromHours(48) + TimeSpan.FromMinutes(1));

        await MatchScenario.AssertProblemAsync(await Put(_ahmet, Entry(_emre.Id, "Present")), HttpStatusCode.Conflict, "attendance.window_closed");
    }

    private async Task CompleteAsync()
    {
        _scene.Clock.Advance(TimeSpan.FromHours(3));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/complete", _ahmet)).StatusCode);
    }

    private static object Entry(Guid playerId, string attendance) => new { playerId, attendance };

    private Task<HttpResponseMessage> Put(string? token, params object[] entries) =>
        _scene.SendAsync("PUT", $"/api/matches/{_matchId}/attendance", token, new { entries });

    private Task<HttpResponseMessage> Get(string? token) =>
        _scene.SendAsync("GET", $"/api/matches/{_matchId}/attendance", token);

    private async Task<string?> AttendanceOfAsync(Guid playerId)
    {
        using var sheet = await ReadOk(await Get(_ahmet));
        return sheet.RootElement.GetProperty("players").EnumerateArray()
            .Single(p => p.GetProperty("playerId").GetGuid() == playerId).GetProperty("attendance").GetString();
    }

    private static async Task<JsonDocument> ReadOk(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
