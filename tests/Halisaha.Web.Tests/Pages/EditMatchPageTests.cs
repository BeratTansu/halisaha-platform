using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Maçı düzenle (Dilim 38): eski bilgiler dolu gelir, değişen gider, yetkisi ya da zamanı olmayan formu görmez.</summary>
public sealed class EditMatchPageTests : PageTestContext
{
    private static readonly Guid MatchId = Guid.Parse("7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f");

    public EditMatchPageTests()
    {
        SignIn();
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":439,"name":"Kadıköy"}]""");
        Api.On("GET api/venues", HttpStatusCode.OK, """[{"id":8,"name":"Moda Spor Tesisi","address":"Caferağa"}]""");
    }

    private IRenderedComponent<EditMatch> OpenPage(string relation = "Organizer", string state = "Open", string startsAt = "2026-12-05T17:15:00+00:00")
    {
        Api.On($"GET api/matches/{MatchId}", HttpStatusCode.OK, $$$"""
            {"id":"{{{MatchId}}}","type":"Mixed","state":"{{{state}}}","startsAt":"{{{startsAt}}}","capacity":14,"teamSize":7,"missingPlayers":3,
             "description":"Üst saha","pricePerPlayer":200,"organizer":{"displayName":"Ahmet Y."},
             "venue":{"id":7,"name":"Arena Halısaha","address":"Moda Cd.","latitude":40.98,"longitude":29.03,"isActive":false,
                      "district":{"id":439,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"}},
             "viewer":{"relation":"{{{relation}}}","requestId":null,"actions":[]}}
            """);
        Navigation.NavigateTo($"/matches/{MatchId}/edit");
        return Render<EditMatch>(p => p.Add(x => x.MatchId, MatchId));
    }

    [Fact]
    public void ItOpensFilled_EvenWithAClosedVenueAndAnOddTime_AndSendsOnlyWhatCanChange()
    {
        Api.On($"PUT api/matches/{MatchId}", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenPage();
        page.WaitForElement("#date");
        Assert.Equal(("2026-12-05", "20:15", "7", "200", "Üst saha"), (page.Find("#date").GetAttribute("value"), page.Find("#time").GetAttribute("value"),
            page.Find("#venue").GetAttribute("value"), page.Find("#price").GetAttribute("value"), page.Find("#description").GetAttribute("value")));

        page.Find("#time").Change("21:00");
        page.Find("#venue").Change("8");
        page.Find("#price").Change("");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal($"/matches/{MatchId}", CurrentPath));
        var body = JsonDocument.Parse(Api.Requests.Single(r => r.Route == $"PUT api/matches/{MatchId}").Body!).RootElement;
        Assert.Equal(["venueId", "startsAt", "description", "pricePerPlayer", "tempo"], body.EnumerateObject().Select(p => p.Name));
        Assert.Equal((8, "2026-12-05T21:00:00+03:00", JsonValueKind.Null),
            (body.GetProperty("venueId").GetInt32(), body.GetProperty("startsAt").GetString(), body.GetProperty("pricePerPlayer").ValueKind));
    }

    [Theory]
    [InlineData("Participant", "Open")]
    [InlineData("Organizer", "Started")]
    [InlineData("Organizer", "Cancelled")]
    public void SomeoneElse_OrAStartedMatch_SeesNoForm(string relation, string state)
    {
        var page = OpenPage(relation, state);

        page.WaitForAssertion(() => Assert.Contains("düzenle", page.Markup, StringComparison.Ordinal));
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".skeleton")));
        Assert.Empty(page.FindAll("form"));
    }

    [Fact]
    public void TheServersRefusal_IsShown_AndTheFormStays()
    {
        Api.On($"PUT api/matches/{MatchId}", () => FakeApi.Problem(HttpStatusCode.Conflict, "match.started"));
        var page = OpenPage();
        page.WaitForElement("form").Submit();

        page.WaitForAssertion(() => Assert.NotEmpty(page.Find("[role=alert]").TextContent));
        Assert.Equal($"/matches/{MatchId}/edit", CurrentPath);
    }
}
