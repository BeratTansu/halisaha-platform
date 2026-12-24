using System.Net;
using Bunit;
using Halisaha.Web.Api;
using Halisaha.Web.Forms;
using Halisaha.Web.Matches;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Dilim 36: oyuncunun gördüğü saha (yol tarifi, telefon, özellikler) ve saha önerisi.</summary>
public sealed class VenueForPlayersTests : PageTestContext
{
    [Fact]
    public void Directions_CarryOnlyTheDestination_WithADotWhateverTheCulture()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
        try
        {
            Assert.Equal("https://www.google.com/maps/dir/?api=1&destination=40.98%2C29.03", VenueText.DirectionsUrl(40.98, 29.03));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("02165551234", "0216 555 12 34")]
    [InlineData("4441234", "444 12 34")]
    public void Phone_IsReadable(string stored, string shown) => Assert.Equal(shown, VenueText.Phone(stored));

    [Fact]
    public void Features_LeaveOutWhatIsNotKnown()
    {
        Assert.Empty(VenueText.Features(null));
        Assert.Empty(VenueText.Features(new VenueFeatures()));
        Assert.Equal(["Kapalı saha", "7'ye 7", "Otopark yok"], VenueText.Features(new VenueFeatures(VenueCover.Covered, [7], HasParking: false)));
    }

    [Fact]
    public void VenueForm_RoundTripsTheNewFields_AndShowsAPhoneRefusalUnderItsField()
    {
        var form = VenueForm.From(new AdminVenue(7, "Arena", "Moda", 40.98, 29.03, true, new(3401, "Kadıköy"), new(34, "İstanbul"), 0, 0, 0,
            "02165551234", new VenueFeatures(VenueCover.Open, [6, 7], true, null)));

        Assert.Equal(("0216 555 12 34", VenueCover.Open, true, null), (form.Phone, form.Cover, form.HasShower, form.HasParking));
        Assert.True(form.TeamSizes.SetEquals([6, 7]));
        Assert.Equal(nameof(VenueForm.Phone), Assert.Single(VenueForm.ErrorsFrom(new ApiError(HttpStatusCode.BadRequest, "venue.invalid_phone", new Dictionary<string, string[]>()), false)).Key);
    }

    [Fact]
    public void Suggesting_SendsNameAndDistrict_AndListsMine()
    {
        SignIn();
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":3401,"name":"Kadıköy"}]""");
        Api.On("GET api/me/venue-suggestions", HttpStatusCode.OK, """
            [{"id":"7c3d4e5f-6a7b-4c8d-8e9f-1a2b3c4d5e6f","name":"Eski Arena","district":{"id":3401,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"},
              "note":null,"status":"NotVerified","createdAt":"2026-12-01T10:00:00+00:00"}]
            """);
        Api.On("POST api/venue-suggestions", () => FakeApi.Problem(HttpStatusCode.Conflict, "venue_suggestion.already_listed"));
        var page = Open<SuggestVenue>("/venues/suggest?provinceId=34&districtId=3401");
        page.WaitForAssertion(() => Assert.Contains("Doğrulanamadı", page.Find("[data-mine]").TextContent, StringComparison.Ordinal));

        page.Find("form").Submit();
        Assert.Equal("Sahanın adını yaz.", page.Find("[role=alert]").TextContent);

        page.Find("#name").Change(" Moda Arena ");
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.Contains("zaten listede", page.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.Equal("Moda Arena", page.Find("#name").GetAttribute("value")!.Trim()); // yazdığı duruyor

        Api.On("POST api/venue-suggestions", HttpStatusCode.Created, """{"id":"7c3d4e5f-6a7b-4c8d-8e9f-1a2b3c4d5e6f"}""");
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.Contains("Moda Arena önerini aldık", page.Find("[data-done]").TextContent, StringComparison.Ordinal));
        Assert.Equal("""{"name":"Moda Arena","districtId":3401,"note":null}""", Api.Requests.Last(r => r.Route == "POST api/venue-suggestions").Body);
    }
}
