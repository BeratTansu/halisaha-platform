using Halisaha.Web.Api;
using Halisaha.Web.Matches;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Matches;

/// <summary>Bildirimlerin Türkçesi (Dilim 21): her türün cümlesi, yaş eşikleri, rozet sayısı.</summary>
public sealed class NotificationTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private static Notification Of(NotificationType type) =>
        new(Guid.NewGuid(), type, Guid.NewGuid(), "Ahmet Y.", Now.AddDays(1), "Moda Halısaha", Now, false);

    [Theory]
    [InlineData(NotificationType.ApplicationReceived, "Ahmet Y. maçına başvurdu")]
    [InlineData(NotificationType.ApplicationAccepted, "Ahmet Y. başvurunu kabul etti")]
    [InlineData(NotificationType.ApplicationRejected, "Ahmet Y. başvurunu reddetti")]
    [InlineData(NotificationType.InvitationReceived, "Ahmet Y. seni maçına davet etti")]
    [InlineData(NotificationType.InvitationAccepted, "Ahmet Y. davetini kabul etti")]
    [InlineData(NotificationType.InvitationRejected, "Ahmet Y. davetini reddetti")]
    [InlineData(NotificationType.RemovedFromRoster, "Ahmet Y. seni kadrodan çıkardı")]
    [InlineData(NotificationType.PlayerLeft, "Ahmet Y. maçından ayrıldı")]
    [InlineData(NotificationType.MatchCancelled, "Maç iptal edildi")]
    [InlineData(NotificationType.MvpAwarded, "Maçın oyuncusu seçildin")]
    [InlineData(NotificationType.WeeklyCall, "Ahmet Y. soruyor: bu hafta var mısın?")]
    [InlineData(NotificationType.WeeklyCallReminder, "Ahmet Y. hâlâ cevabını bekliyor: bu hafta var mısın?")]
    [InlineData(NotificationType.WeeklyDeclined, "Ahmet Y. bu hafta gelemiyor")]
    [InlineData(NotificationType.WeeklyOpened, "Haftalık maçın açıldı, kadrona soruldu")]
    [InlineData(NotificationType.WeeklyStopped, "Haftalık maçın durdu: saha artık listede yok")]
    [InlineData(NotificationType.MatchReminder, "Maçın yaklaşıyor")]
    [InlineData(NotificationType.VenueSuggestionApproved, "Önerdiğin saha eklendi, artık orada maç açabilirsin")]
    public void EveryType_HasItsSentence(NotificationType type, string sentence)
    {
        Assert.Equal(sentence, NotificationText.Sentence(Of(type)));
    }

    /// <summary>Karar 42: takım olaylarının cümlesi ve gittiği yer. Seçilmeyene "seçilmedin" ya da "yedeksin" denmez.</summary>
    [Theory]
    [InlineData(NotificationType.SquadInvitationReceived, "Ahmet Y. seni Kartallar takımına çağırdı", "/teams")]
    [InlineData(NotificationType.SquadMemberJoined, "Ahmet Y. Kartallar takımına katıldı", "/teams/T")]
    [InlineData(NotificationType.SquadMemberRemoved, "Kartallar takımından çıkarıldın", "/teams")]
    [InlineData(NotificationType.SquadNameReset, "Takımının adı uygunsuz bulundu ve sıfırlandı. Yeni bir ad ver", "/teams/T/edit")]
    [InlineData(NotificationType.SquadMatchCall, "Kartallar maç yapıyor, var mısın?", "/matches/M")]
    [InlineData(NotificationType.SquadRosterNotChosen, "Bu maç kadro doldu, yer açılırsa haber veririz", "/matches/M")]
    [InlineData(NotificationType.SquadRosterReminder, "Maç yaklaşıyor, kadroyu seçmedin", "/matches/M/squad")]
    public void TeamEvents_HaveTheirSentenceAndAddress(NotificationType type, string sentence, string href)
    {
        var item = Of(type) with { SquadId = Guid.NewGuid(), SquadName = "Kartallar" };

        Assert.Equal(sentence, NotificationText.Sentence(item));
        Assert.Equal(href, NotificationText.Href(item).Replace(item.SquadId.ToString()!, "T").Replace(item.MatchId.ToString()!, "M"));
    }

    /// <summary>Sunucuya eklenen her tür istemcide de var ve genel cümleye düşmüyor.</summary>
    [Fact]
    public void NoType_FallsBackToTheGenericSentence() =>
        Assert.All(Enum.GetValues<NotificationType>(), type => Assert.NotEqual("Maçında bir gelişme var", NotificationText.Sentence(Of(type))));

    [Fact]
    public void EveryType_HasATone()
    {
        Assert.All(Enum.GetValues<NotificationType>(), type => Assert.Contains(NotificationText.Tone(type), new[] { "ok", "info", "warn", "bad" }));
        Assert.Equal("bad", NotificationText.Tone(NotificationType.RemovedFromRoster));
    }

    [Theory]
    [InlineData(0, "az önce")]
    [InlineData(59, "az önce")] // saniye
    [InlineData(60, "1 dk")]
    [InlineData(59 * 60 + 59, "59 dk")]
    [InlineData(3600, "1 sa")]
    [InlineData(23 * 3600 + 3599, "23 sa")]
    [InlineData(24 * 3600, "dün")]
    [InlineData(48 * 3600 - 1, "dün")]
    [InlineData(48 * 3600, "2 gün")]
    [InlineData(29 * 24 * 3600, "29 gün")]
    public void Age_ThresholdsAreExact(int secondsAgo, string text)
    {
        Assert.Equal(text, NotificationText.Age(Now.AddSeconds(-secondsAgo), new FixedClock(Now)));
    }

    [Theory]
    [InlineData(1, "1")]
    [InlineData(9, "9")]
    [InlineData(10, "9+")]
    public void Count_CapsAtNinePlus(int unread, string text)
    {
        Assert.Equal(text, NotificationText.Count(unread));
    }

    // Dilim 22: MVP bildiriminin aktörü yok (sunucu null gönderir); cümle ad kullanmaz, nokta yeşil.
    [Fact]
    public void Mvp_HasNoActor_AndIsGood()
    {
        var mvp = Of(NotificationType.MvpAwarded) with { ActorName = null };

        Assert.Equal("Maçın oyuncusu seçildin", NotificationText.Sentence(mvp));
        Assert.Equal("ok", NotificationText.Tone(NotificationType.MvpAwarded));
        Assert.Equal($"/matches/{mvp.MatchId}", NotificationText.Href(mvp));
    }

}
