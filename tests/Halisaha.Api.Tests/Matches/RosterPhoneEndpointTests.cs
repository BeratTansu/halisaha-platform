using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// G2 uçtan uca (Dilim 14): kadroda telefon. Kim görür (yalnızca kadrodakiler), kimin numarası (yalnızca "kadroma göster"i
/// açanın) ve ne zamana kadar (maç açık ve başlangıçtan 3 saat geçmemiş). Sınır testleri SQL'deki eşitsizliği domain'deki
/// <c>RosterPhones</c>'a bağlar.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RosterPhoneEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string AhmetPhone = "0532 418 27 17";
    private const string MertPhone = "+90 541 200 30 40";
    private const string EmrePhone = "0505 220 11 40";
    private const string CanPhone = "0544 111 22 33";

    private MatchScenario _scene = null!;
    private string _ahmet = null!;
    private string _mert = null!;
    private string _emre = null!;
    private string _can = null!;
    private string _deniz = null!;
    private Guid _matchId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_, _ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        (_, _mert) = await _scene.RegisterAsync("Mert", "Kaya");
        (_, _emre) = await _scene.RegisterAsync("Emre", "Koç");
        (_, _can) = await _scene.RegisterAsync("Can", "Demir");
        (_, _deniz) = await _scene.RegisterAsync("Deniz", "Ak");

        await PutPhoneAsync(_ahmet, AhmetPhone, show: true);
        await PutPhoneAsync(_mert, MertPhone, show: true);
        await PutPhoneAsync(_emre, EmrePhone, show: false); // numarası var ama göstermiyor
        await PutPhoneAsync(_can, CanPhone, show: true); // başvurdu, kabul edilmedi

        _matchId = await _scene.CreateMatchAsync(_ahmet);
        await _scene.JoinAsync(_matchId, _ahmet, _mert);
        await _scene.JoinAsync(_matchId, _ahmet, _emre);
        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/applications", _can)).StatusCode);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task OnTheRoster_EveryoneSeesTheNumbersOfThoseWhoShowThem_IncludingTheirOwn()
    {
        var expected = new Dictionary<string, string?> { ["Ahmet Y."] = AhmetPhone, ["Mert K."] = MertPhone, ["Emre K."] = null };

        Assert.Equal(expected, await PhonesAsync(_ahmet));
        Assert.Equal(expected, await PhonesAsync(_mert));
        Assert.Equal(expected, await PhonesAsync(_emre)); // göstermeyen başkalarınınkini yine görür: anahtar yalnızca kendi numarası için
    }

    [Fact]
    public async Task AnApplicantAndAStranger_SeeTheRosterWithoutAnyNumber()
    {
        var none = new Dictionary<string, string?> { ["Ahmet Y."] = null, ["Mert K."] = null, ["Emre K."] = null };

        Assert.Equal(none, await PhonesAsync(_can));
        Assert.Equal(none, await PhonesAsync(_deniz));
    }

    [Fact]
    public async Task ThreeHoursAfterTheStart_TheNumbersAreGone_OneSecondBefore_TheyAreStillThere()
    {
        await MoveClockToAsync(TimeSpan.FromHours(3) - TimeSpan.FromSeconds(1));
        Assert.Equal(MertPhone, (await PhonesAsync(_ahmet))["Mert K."]);

        _scene.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.All((await PhonesAsync(_ahmet)).Values, Assert.Null);
    }

    [Fact]
    public async Task ACancelledMatch_ShowsNoNumbers()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/cancel", _ahmet)).StatusCode);

        Assert.All((await PhonesAsync(_mert)).Values, Assert.Null);
    }

    [Fact]
    public async Task ACompletedMatch_ShowsNoNumbers_EvenWithinThreeHours()
    {
        await MoveClockToAsync(TimeSpan.FromMinutes(70));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/complete", _ahmet)).StatusCode);

        Assert.All((await PhonesAsync(_mert)).Values, Assert.Null);
    }

    [Fact]
    public async Task SwitchingOff_OrDeletingTheNumber_RemovesItAtOnce()
    {
        await PutPhoneAsync(_ahmet, AhmetPhone, show: false);
        await PutPhoneAsync(_mert, null, show: false);

        Assert.All((await PhonesAsync(_emre)).Values, Assert.Null);
    }

    [Fact]
    public async Task LeavingTheRoster_LosesTheOthersNumbers()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/leave", _mert)).StatusCode);

        Assert.Null((await PhonesAsync(_mert))["Ahmet Y."]);
    }

    /// <summary>Saati maçın başlangıcına göre ayarlar (başlangıç API'den okunur; kurulumda saat ilerledi).</summary>
    private async Task MoveClockToAsync(TimeSpan afterStart)
    {
        using var match = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{_matchId}", _ahmet));
        var startsAt = match.RootElement.GetProperty("startsAt").GetDateTimeOffset();
        _scene.Clock.Advance(startsAt + afterStart - _scene.Clock.GetUtcNow());
    }

    private async Task PutPhoneAsync(string token, string? phone, bool show) =>
        Assert.Equal(HttpStatusCode.NoContent,
            (await _scene.SendAsync("PUT", "/api/me/phone", token, new { phoneNumber = phone, showOnRoster = show })).StatusCode);

    private async Task<Dictionary<string, string?>> PhonesAsync(string token)
    {
        var response = await _scene.SendAsync("GET", $"/api/matches/{_matchId}/roster", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("players").EnumerateArray().ToDictionary(
            p => p.GetProperty("displayName").GetString()!,
            p => p.GetProperty("phone").ValueKind == JsonValueKind.Null ? null : p.GetProperty("phone").GetString());
    }
}
