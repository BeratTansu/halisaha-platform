using Halisaha.Web.Api;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Tests.Forms;

/// <summary>Tanıtımda seçilen forma adreste taşınır; adresi herkes yazabilir.</summary>
public sealed class KitTests
{
    [Fact]
    public void WhatIsWrittenToTheAddress_IsReadBack()
    {
        var kit = new Kit(new Jersey(JerseyColor.Turquoise, 7), Position.Forward);
        Assert.Equal("/register?color=Turquoise&number=7&position=Forward", kit.RegisterUrl);
        Assert.Equal("/me/jersey?color=Turquoise&number=7", kit.ChooseUrl);

        Assert.True(Kit.TryParse("Turquoise", "7", "Forward", out var read));
        Assert.Equal(kit, read);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("White", null)]
    [InlineData("White", "0")]
    [InlineData("White", "100")]
    [InlineData("White", "-5")]
    [InlineData("White", "on")]
    [InlineData("Gold", "10")]
    [InlineData("3", "10")]
    public void AnUnknownColorOrNumber_IsNoKit(string? color, string? number) =>
        Assert.False(Kit.TryParse(color, number, "Forward", out _));

    [Theory]
    [InlineData(null)]
    [InlineData("Libero")]
    [InlineData("1")]
    public void AnUnknownPosition_IsLeftOut_TheJerseyStays(string? position)
    {
        Assert.True(Kit.TryParse("White", "10", position, out var kit));
        Assert.Null(kit.Position);
        Assert.Equal("/register?color=White&number=10", kit.RegisterUrl);
    }
}
