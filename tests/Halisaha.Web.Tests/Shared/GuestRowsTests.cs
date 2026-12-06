using Bunit;
using Halisaha.Web.Api;
using Halisaha.Web.Components;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Tests.Shared;

/// <summary>Dilim 17 (17-3 B): +1 satırları. Sayaç satır açar/kapatır, organizatör istediği satırı çıkarır, ad önizlemesi.</summary>
public sealed class GuestRowsTests : BunitContext
{
    private IRenderedComponent<GuestRows> Render(List<GuestRow> rows, int max = 13) =>
        Render<GuestRows>(p => p.Add(c => c.Rows, rows).Add(c => c.Max, max));

    [Fact]
    public void PlusAddsARow_MinusRemovesTheLast_UpToTheMax()
    {
        var rows = new List<GuestRow>();
        var component = Render(rows, max: 2);

        component.Find("[data-guest-plus]").Click();
        component.Find("[data-guest-plus]").Click();
        Assert.Equal(2, component.FindAll(".guest-row").Count);
        Assert.True(component.Find("[data-guest-plus]").HasAttribute("disabled"));

        rows[0].Name = "Eren";
        component.Find("[data-guest-minus]").Click();
        Assert.Equal("Eren", Assert.Single(rows).Name);
    }

    [Fact]
    public void Remove_TakesOutThatRow_TheOrganizerChooses()
    {
        var eren = new GuestRow { Id = Guid.NewGuid(), Name = "Eren E." };
        var kaan = new GuestRow { Id = Guid.NewGuid(), Name = "Kaan T." };
        var rows = new List<GuestRow> { eren, kaan };
        var component = Render(rows);

        component.FindAll("[data-guest-remove]")[0].Click();

        Assert.Equal([kaan], rows);
    }

    [Fact]
    public void TheName_IsPreviewedAsTheRosterWillShowIt()
    {
        var rows = new List<GuestRow> { new() };
        var component = Render(rows);

        component.Find("#guest-0").Input("eren erkul");

        Assert.Equal("Kadroda: eren E.", component.Find(".guest-preview").TextContent);
        Assert.Equal("eren erkul", rows[0].Name);
    }

    [Fact]
    public void ABadName_IsMarkedOnThatRow()
    {
        var component = Render([new GuestRow { Name = "Eren 2" }]);

        Assert.Contains("harf", component.Find("#guest-0-error").TextContent);
        Assert.Equal("Kadroda: +1", component.Find(".guest-preview").TextContent);
    }

    [Fact]
    public void ThePosition_TogglesOff_WhenTappedAgain()
    {
        var rows = new List<GuestRow> { new() };
        var component = Render(rows);

        component.Find("[data-position='Goalkeeper']").Click();
        Assert.Equal(Position.Goalkeeper, rows[0].Position);
        Assert.Empty(component.Find(".guest-foot .hint").TextContent);

        component.Find("[data-position='Goalkeeper']").Click();
        Assert.Null(rows[0].Position);
        Assert.Contains("boş bir yere", component.Find(".guest-foot .hint").TextContent);
    }

    [Theory]
    [InlineData("ali ince", "ali İ.")]
    [InlineData("cem ışık", "cem I.")]
    [InlineData("Mehmet Ali Kaya", "Mehmet Ali K.")]
    [InlineData("  ", "+1")]
    [InlineData("Eren E.", "Eren E.")]
    public void Preview_FollowsTheServersRule(string name, string preview) =>
        Assert.Equal(preview, new GuestRow { Name = name }.Preview);
}
