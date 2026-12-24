using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Tests;

/// <summary>"Görüldü" ayarı (Dilim 33).</summary>
public class ReadReceiptTests
{
    private static readonly DateTimeOffset Now = TestData.Now;

    [Fact]
    public void ItStartsOn_FromTheBeginning()
    {
        var profile = Profile();

        Assert.True(profile.ReadReceipts);
        Assert.Null(profile.ReadReceiptsSince);
    }

    [Fact]
    public void TurningItOnAgain_CountsFromThatMoment()
    {
        var profile = Profile();

        profile.SetReadReceipts(false, Now);
        Assert.False(profile.ReadReceipts);
        profile.SetReadReceipts(true, Now.AddHours(1));

        Assert.True(profile.ReadReceipts);
        Assert.Equal(Now.AddHours(1), profile.ReadReceiptsSince);
    }

    /// <summary>Profil formu her kaydedişte ayarı da gönderir; ad değiştirmek eski "görüldü"leri silmemeli.</summary>
    [Fact]
    public void SavingItOn_WhenItIsAlreadyOn_ChangesNothing()
    {
        var profile = Profile();

        profile.SetReadReceipts(true, Now);

        Assert.Null(profile.ReadReceiptsSince);
    }

    [Fact]
    public void ADeletedAccount_CannotChangeIt()
    {
        var profile = Profile();
        profile.MarkDeleted(Now);

        Assert.Equal("profile.deleted", Assert.Throws<DomainException>(() => profile.SetReadReceipts(false, Now)).Code);
    }

    private static PlayerProfile Profile() => new(Guid.NewGuid(), Position.Forward, 34001);
}
