using System.Net;
using Halisaha.Web.Api;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Tests.Forms;

/// <summary>Dilim 36a: haritadan yapıştırılan konum ve sunucunun reddinin alana dönmesi.</summary>
public class VenueFormTests
{
    [Theory]
    [InlineData("40.98123, 29.02345")]
    [InlineData("  (40.98123,29.02345) ")]
    [InlineData("40.98123 29.02345")]
    [InlineData("https://www.google.com/maps/@40.98123,29.02345,17z")]
    [InlineData("https://www.google.com/maps/place/Arena/@41.5,28.5,17z/data=!3m1!8m2!3d40.98123!4d29.02345")] // ekranın ortası değil, işaretli yer
    [InlineData("https://maps.google.com/?q=40.98123,29.02345")]
    [InlineData("https://www.google.com/maps/search/?api=1&query=40.98123%2C29.02345")]
    public void Location_IsReadFromWhatMapsGives(string text)
    {
        Assert.Equal((40.98123, 29.02345), VenueForm.ParsePoint(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Moda Cd. 12")]
    [InlineData("40.98123")]
    [InlineData("40,98123, 29,02345")] // virgüllü ondalık: tahmin etmek yerine sorulur
    [InlineData("https://maps.app.goo.gl/AbC123")]
    public void Location_WithoutACoordinate_IsNotGuessed(string text)
    {
        Assert.Null(VenueForm.ParsePoint(text));
    }

    [Fact]
    public void Validate_NamesEveryMissingField_AndExplainsShortLinks()
    {
        Assert.Equal(["Address", "DistrictId", "Location", "Name"], new VenueForm().Validate().Keys.Order());

        var errors = new VenueForm { Name = "Arena", Address = "Moda", DistrictId = 1, Location = "https://maps.app.goo.gl/AbC" }.Validate();
        Assert.StartsWith("Kısa bağlantıda koordinat yok.", Assert.Single(errors).Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("venue.outside_turkey", "Location")]
    [InlineData("venue.district_not_found", "DistrictId")]
    [InlineData("venue.not_found", "")]
    [InlineData("bilinmeyen", "")]
    public void ServerRefusal_LandsOnTheRightField(string code, string field)
    {
        var error = new ApiError(HttpStatusCode.BadRequest, code, new Dictionary<string, string[]>());

        Assert.Equal(field, Assert.Single(VenueForm.ErrorsFrom(error, unreachable: false)).Key);
    }

    [Theory]
    [InlineData("ÇAĞDAŞ ARENA", " Cagdas Arena ", true)]
    [InlineData("Işık", "isik", true)]
    [InlineData("Arena", "Arena 2", false)]
    public void SameName_IgnoresCaseAndTurkishMarks(string one, string other, bool same)
    {
        Assert.Equal(same, VenueForm.IsSameName(one, other));
    }
}
