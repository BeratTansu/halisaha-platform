using System.Net;
using Bunit;
using Halisaha.Web.Components;
using Halisaha.Web.Session;
using Halisaha.Web.Tests.TestDoubles;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Bildirim teklifi ve Profil'deki ayar. Tarayıcıda ikisi de yok.</summary>
public sealed class PhoneAlertsCardTests : PageTestContext
{
    private readonly FakePhone _phone = new();

    public PhoneAlertsCardTests()
    {
        Api.On("GET api/auth/options", HttpStatusCode.OK, """{"google":true,"phoneAlerts":true}""");
        Api.On("POST api/mobile/phone", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Api.On("POST api/mobile/phone/forget", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Api.On("POST api/mobile/phone/alerts", HttpStatusCode.OK, """{"now":"2026-12-04T12:00:00+00:00","notifications":[],"chats":[]}""");
        SignIn();
    }

    private void OnThePhone() => Services.AddSingleton(new PhoneAlerts(Api.Client(), _phone, new FakeVault { Token = "oturum" }, Tokens, Clock));

    [Fact]
    public void InTheBrowser_NothingIsDrawn_AndNothingIsAsked()
    {
        Assert.Empty(Render<PhoneAlertsCard>().Markup.Trim());
        Assert.Empty(Render<PhoneAlertSettings>().Markup.Trim());
        Assert.Empty(Api.Requests);
    }

    [Fact]
    public void Accepting_TurnsItOn_AndTheCardLeaves()
    {
        OnThePhone();
        var card = Render<PhoneAlertsCard>();
        card.WaitForElement("[data-alerts-on]").Click();
        card.WaitForAssertion(() => Assert.Empty(card.FindAll("[data-alerts-card]")));
        Assert.Contains("POST api/mobile/phone", Api.Routes);
    }

    [Fact]
    public void NotNow_IsRespected()
    {
        OnThePhone();
        var card = Render<PhoneAlertsCard>();
        card.WaitForElement("[data-alerts-later]").Click();
        card.WaitForAssertion(() => Assert.Empty(card.FindAll("[data-alerts-card]")));
        Assert.Empty(Render<PhoneAlertsCard>().FindAll("[data-alerts-card]"));
        Assert.DoesNotContain("POST api/mobile/phone", Api.Routes);
    }

    [Fact]
    public void Settings_OpenAndCloseIt_AndExplainADenial()
    {
        OnThePhone();
        _phone.WillAllow = false;
        var settings = Render<PhoneAlertSettings>();
        settings.WaitForElement("[data-alerts-on]").Click();
        Assert.Contains("izin vermedi", settings.WaitForElement("[role=alert]").TextContent);
        settings.Find("[data-alerts-settings]").Click();
        Assert.Equal(1, _phone.SettingsOpened);

        _phone.WillAllow = true;
        settings.Find("[data-alerts-on]").Click();
        settings.WaitForElement("[data-alerts-off]").Click();
        settings.WaitForElement("[data-alerts-on]");
        Assert.Contains("POST api/mobile/phone/forget", Api.Routes);
    }
}
