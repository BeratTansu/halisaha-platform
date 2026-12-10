using Halisaha.Application.Queries.Listings;

namespace Halisaha.Application.Tests.Queries.Listings;

/// <summary>Karar 19-8 (K-A): modele kişisel veri gitmez. Maç bilgisi (saat, kaça kaç, ücret, gün) bozulmaz.</summary>
public class ListingSanitizerTests
{
    private static readonly HashSet<string> NoVenues = [];

    [Theory]
    [InlineData("Ara: 0532 123 45 67")]
    [InlineData("Ara: +90 532 123 4567")]
    [InlineData("Ara: (0532) 123-45-67")]
    [InlineData("Ara: 05321234567")]
    public void Phones_AreMasked(string text)
    {
        var masked = ListingSanitizer.Mask(text, NoVenues);

        Assert.Equal("Ara: [TELEFON]", masked);
    }

    [Fact]
    public void Emails_AreMasked()
    {
        Assert.Equal("Yaz: [E-POSTA] lütfen", ListingSanitizer.Mask("Yaz: ahmet.y+mac@gmail.com lütfen", NoVenues));
    }

    [Fact]
    public void Names_AreMasked_InAnyCase_AndBeforeASuffix()
    {
        var masked = ListingSanitizer.Mask("Ahmet de geliyor, MEHMET'le konuştum, ayşe yılmaz kaleci", NoVenues);

        Assert.Equal("[AD] de geliyor, [AD]'le konuştum, [AD] [AD] kaleci", masked);
    }

    [Fact]
    public void MatchDetails_StayIntact()
    {
        const string text = "Cuma akşam 21:00, 7'ye 7 karma, 3 kişi eksik, kişi başı 150₺, sarı forma, ışıklı saha";

        Assert.Equal(text, ListingSanitizer.Mask(text, NoVenues));
    }

    [Fact]
    public void RemoveContacts_DropsPhoneAndEmail_ButKeepsTheRest()
    {
        Assert.Equal("Ahmet ara: veya", ListingSanitizer.RemoveContacts("Ahmet ara: 0532 123 45 67 veya a.b@c.com"));
        Assert.Equal("Saat 21:00, 7'ye 7", ListingSanitizer.RemoveContacts("Saat 21:00, 7'ye 7"));
    }

    [Fact]
    public void WordsOfOurVenueNames_AreNotMasked()
    {
        // "Yıldız" bir soyad, ama bizim sahamızın adı: maskelenirse saha eşleşmez.
        var masked = ListingSanitizer.Mask("Yıldız Halı Saha'da, Yıldız abi organize ediyor", new HashSet<string> { "yildiz", "hali", "saha" });

        Assert.Equal("Yıldız Halı Saha'da, Yıldız abi organize ediyor", masked);
    }
}
