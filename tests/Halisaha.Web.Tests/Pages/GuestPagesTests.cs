using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Device;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Misafir: giriş yapmadan Ana sayfa ve Maç bul. İlçesi cihazında durur; istekler yalnızca girişsiz uçlara gider.</summary>
public sealed class GuestPagesTests : PageTestContext
{
    private const string Search = "POST api/public/matches/search";
    private const string Match = """
        {"id":"7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f","type":"Mixed","startsAt":"2026-12-04T17:00:00+00:00","capacity":14,"teamSize":7,"missingPlayers":3,
         "venue":{"id":5,"name":"Arena Halısaha","district":"Kadıköy"},"distanceKm":null,"pricePerPlayer":200,"tempo":"Casual"}
        """;

    public GuestPagesTests()
    {
        JSInterop.SetupVoid("localStorage.setItem", _ => true).SetVoidResult();
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":439,"name":"Kadıköy"}]""");
        Api.On(Search, HttpStatusCode.OK, Page(Match));
    }

    [Fact]
    public void TheFirstVisit_AsksTheDistrict_ThenShowsTheMatches_AndRemembersItOnTheDevice()
    {
        Stored(null);
        var page = Open<HomeFeedPage>("/home");
        Assert.DoesNotContain(Search, Api.Routes);

        page.WaitForElement("#province option[value='34']");
        page.Find("#province").Change("34");
        page.WaitForAssertion(() => Assert.False(page.Find("#district").HasAttribute("disabled")));
        page.Find("#district").Change("439");

        page.WaitForElement(".match-card");
        Assert.Equal(439, Body().GetProperty("districtId").GetInt32());
        Assert.Contains("Kadıköy", page.Find("#guest-matches-title").TextContent, StringComparison.Ordinal);
        var saved = JSInterop.VerifyInvoke("localStorage.setItem");
        Assert.Equal(439, JsonDocument.Parse((string)saved.Arguments[1]!).RootElement.GetProperty("Id").GetInt32());
        Assert.DoesNotContain(Api.Routes, r => r.StartsWith("GET api/me", StringComparison.Ordinal));
    }

    [Fact]
    public void TheNextVisit_OpensWithTheRememberedDistrict_OnHomeAndSearch()
    {
        Stored("""{"Id":439,"Name":"Kadıköy"}""");

        Open<HomeFeedPage>("/home").WaitForElement(".match-card");
        Assert.Equal(439, Body().GetProperty("districtId").GetInt32());

        var search = Open<Search>("/search");
        search.WaitForElement(".match-card");
        Assert.Equal("İlçe: Kadıköy", search.Find(".segment[aria-pressed='true']").TextContent.Trim());
        Assert.Equal(439, Body().GetProperty("districtId").GetInt32());
        Assert.Equal([Search, Search], Api.Routes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("bozuk")]
    [InlineData("""{"Id":0,"Name":""}""")]
    public void SearchWithoutADistrict_AsksForOne_InsteadOfAnError(string? stored)
    {
        Stored(stored);

        var page = Open<Search>("/search");

        Assert.Contains("Aramak için bir ilçe seç.", page.WaitForElement(".empty-title").TextContent, StringComparison.Ordinal);
        Assert.NotNull(page.Find("#province"));
        Assert.DoesNotContain(Search, Api.Routes);
    }

    [Fact]
    public void NearMe_WorksForAGuest()
    {
        Stored(null);
        JSInterop.Setup<DeviceLocationResult>("halisahaLocation.current").SetResult(new DeviceLocationResult(true, 41, 29, null));

        Open<Search>("/search?near=true").WaitForElement(".match-card");

        Assert.Equal(41, Body().GetProperty("latitude").GetDouble());
    }

    [Fact]
    public void AnEmptyDistrict_SuggestsOpeningAMatch()
    {
        Stored("""{"Id":439,"Name":"Kadıköy"}""");
        Api.On(Search, HttpStatusCode.OK, Page());

        var page = Open<HomeFeedPage>("/home");

        Assert.Equal("Burada açık maç yok.", page.WaitForElement(".empty-title").TextContent);
        Assert.Equal("/matches/new", page.Find(".empty-state a").GetAttribute("href"));
    }

    private void Stored(string? value) => JSInterop.Setup<string?>("localStorage.getItem", _ => true).SetResult(value);

    private static string Page(params string[] items) => $$"""{"items":[{{string.Join(',', items)}}],"page":1,"pageSize":20,"hasMore":false,"days":[],"nearby":null}""";

    private JsonElement Body() => JsonDocument.Parse(Api.Requests.Last(r => r.Route == Search).Body!).RootElement;
}
