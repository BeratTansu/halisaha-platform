using System.Net;
using System.Text.Json;
using Halisaha.Web.Api;
using Halisaha.Web.Forms;
using Halisaha.Web.Tests.TestDoubles;
using MatchType = Halisaha.Web.Api.MatchType;

namespace Halisaha.Web.Tests.Forms;

/// <summary>Maç aç formunun tarayıcı kuralları (sunucunun kopyası) ve sunucu reddinin alana dönüşü.</summary>
public sealed class NewMatchFormTests
{
    // Cuma 4 Aralık 2026, 15:00 İstanbul.
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero));

    private static NewMatchForm Valid() => new()
    {
        VenueId = 7,
        Date = new DateOnly(2026, 12, 4),
        Time = new TimeOnly(20, 0),
        TeamSize = 7,
        ExternalPlayerCount = 2,
    };

    [Fact]
    public void AValidForm_HasNoErrors() => Assert.Empty(Valid().Validate(Clock));

    [Fact]
    public void StartsAt_IsTheLocalTimeWithItsOffset()
    {
        var startsAt = Valid().StartsAt(FixedClock.Istanbul)!.Value;

        Assert.Equal((new DateTime(2026, 12, 4, 20, 0, 0), TimeSpan.FromHours(3)), (startsAt.DateTime, startsAt.Offset));
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 17, 0, 0, TimeSpan.Zero), startsAt); // aynı an, UTC
    }

    [Fact]
    public void TheRequest_HasTheServersFieldNames_AndNoOrganizer()
    {
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(Valid().ToRequest(FixedClock.Istanbul), ApiJson.Options));

        Assert.Equal(
            ["description", "externalPlayerCount", "guests", "pricePerPlayer", "repeatsWeekly", "seekOpponent", "squadId", "startsAt", "teamSize", "tempo", "type", "venueId"],
            json.RootElement.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("2026-12-04T20:00:00+03:00", json.RootElement.GetProperty("startsAt").GetString());
        Assert.Equal("Mixed", json.RootElement.GetProperty("type").GetString());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("description").ValueKind); // boş açıklama null
    }

    [Theory]
    [InlineData(null, "VenueId", "Bir saha seç.")]
    public void NoVenue(int? venue, string field, string text)
    {
        var form = Valid();
        form.VenueId = venue;

        Assert.Equal(text, form.Validate(Clock)[field]);
    }

    [Theory]
    [InlineData(4, 15, 0, "Time", "Bu saat geçti. İleri bir saat seç.")]  // tam şu an: geçmiş sayılır (sunucu: now >= startsAt)
    [InlineData(4, 14, 30, "Time", "Bu saat geçti. İleri bir saat seç.")]
    public void APastTime_IsRejectedInTheUsersTimeZone(int day, int hour, int minute, string field, string text)
    {
        var form = Valid();
        (form.Date, form.Time) = (new DateOnly(2026, 12, day), new TimeOnly(hour, minute));

        Assert.Equal(text, form.Validate(Clock)[field]);
    }

    /// <summary>Dilim 34: boş serbest; kuruş, harf, eksi ve sınır dışı alanın altında söylenir, sessizce atılmaz.</summary>
    [Theory]
    [InlineData("", null, false)]
    [InlineData(" 350 ", 350, false)]
    [InlineData("5000", 5000, false)]
    [InlineData("5001", 5001, true)]
    [InlineData("0", 0, true)]
    [InlineData("-350", null, true)]
    [InlineData("350,50", null, true)]
    [InlineData("1.250", null, true)]
    [InlineData("bedava", null, true)]
    public void ThePrice(string text, int? lira, bool rejected)
    {
        var form = Valid();
        form.Price = text;

        Assert.Equal(lira, form.PricePerPlayer);
        Assert.Equal(rejected, form.Validate(Clock).ContainsKey("Price"));
    }

    [Fact]
    public void ThirtyDaysAhead_IsTheLimit()
    {
        var form = Valid();
        (form.Date, form.Time) = (new DateOnly(2027, 1, 3), new TimeOnly(15, 0)); // tam 30 gün: olur
        Assert.Empty(form.Validate(Clock));

        form.Time = new TimeOnly(15, 30); // 30 gün + 30 dk
        Assert.Equal("En fazla 30 gün sonrası için maç açılabilir.", form.Validate(Clock)["Date"]);
    }

    [Theory]
    [InlineData(MatchType.Mixed, 1, "Takım 2 ile 11 kişi arasında olmalı.")]
    [InlineData(MatchType.Mixed, 12, "Takım 2 ile 11 kişi arasında olmalı.")]
    [InlineData(MatchType.WithOpponent, 12, "Takım 2 ile 11 kişi arasında olmalı.")]
    [InlineData(MatchType.Mixed, 2, null)]
    [InlineData(MatchType.WithOpponent, 11, null)]
    public void TeamSize(MatchType type, int teamSize, string? text)
    {
        var form = Valid();
        (form.Type, form.TeamSize, form.ExternalPlayerCount) = (type, teamSize, 0);

        Assert.Equal(text, form.Validate(Clock).GetValueOrDefault("TeamSize"));
    }

    [Theory]
    [InlineData(MatchType.Mixed, 7, 14)]        // iki takım da platformdan
    [InlineData(MatchType.WithOpponent, 7, 7)]  // rakip dışarıdan: yalnızca bizim takım (Berat'ın 14 → 14 kişilik takım hatası)
    public void Capacity_IsComputedFromTheTeamSize(MatchType type, int teamSize, int capacity)
    {
        var form = Valid();
        (form.Type, form.TeamSize) = (type, teamSize);

        Assert.Equal(capacity, form.Capacity);
    }

    [Fact]
    public void External_InAMatchWithAnOpponent_CountsOnlyOurTeam()
    {
        var form = Valid();
        (form.Type, form.TeamSize, form.ExternalPlayerCount) = (MatchType.WithOpponent, 7, 7); // 7 + sen = 8 > 7

        Assert.Equal("Seninle birlikte kişi sayısını aşıyor.", form.Validate(Clock)["ExternalPlayerCount"]);
    }

    [Theory]
    [InlineData(13, null)]  // 14 kişilik: organizatör + 13
    [InlineData(14, "Seninle birlikte kişi sayısını aşıyor.")]
    [InlineData(-1, "Sayı eksi olamaz.")]
    public void External_LeavesRoomForTheOrganizer(int external, string? text)
    {
        var form = Valid();
        form.ExternalPlayerCount = external;

        Assert.Equal(text, form.Validate(Clock).GetValueOrDefault("ExternalPlayerCount"));
    }

    [Fact]
    public void Description_UpTo500()
    {
        var form = Valid();
        form.Description = new string('a', 500);
        Assert.Empty(form.Validate(Clock));

        form.Description = new string('a', 501);
        Assert.Contains("Description", form.Validate(Clock).Keys);
    }

    [Theory]
    [InlineData("match.venue_inactive", "VenueId")]
    [InlineData("match.venue_not_found", "VenueId")]
    [InlineData("match.start_in_past", "Time")]
    [InlineData("match.start_too_far", "Date")]
    [InlineData("match.invalid_team_size", "TeamSize")]
    [InlineData("match.mixed_capacity_odd", "TeamSize")]
    [InlineData("match.capacity_exceeded", "ExternalPlayerCount")]
    [InlineData("match.description_too_long", "Description")]
    [InlineData("match.invalid_price", "Price")]
    [InlineData("match.player_profile_required", "")]
    [InlineData("something.new", "")]
    public void TheServersRejection_LandsUnderTheRightField(string code, string field) =>
        Assert.Equal([field], NewMatchForm.ErrorsFrom(new ApiError(HttpStatusCode.BadRequest, code, new Dictionary<string, string[]>())).Keys);

    [Fact]
    public void AValidationFailure_UsesTheFieldTheServerNamed() =>
        Assert.Equal(["TeamSize"], NewMatchForm.ErrorsFrom(new ApiError(HttpStatusCode.BadRequest, "validation.failed",
            new Dictionary<string, string[]> { ["teamSize"] = ["must not be empty"] })).Keys);

    [Fact]
    public void Times_AreEveryHalfHour() =>
        Assert.Equal((48, new TimeOnly(0, 0), new TimeOnly(23, 30)), (NewMatchForm.Times.Count, NewMatchForm.Times[0], NewMatchForm.Times[^1]));
}
