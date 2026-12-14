using System.Net;
using System.Net.Http.Json;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// Dilim 27 testlerinin ortak adımları. Havuz il çapında hesaplanır: paylaşılan veritabanında her test kendi ilinde çalışır
/// (<paramref name="provinceIndex"/>: büyükten küçüğe il sırası; 30'dan itibaren bu dilimin, diğer testler 1–2'yi kullanıyor).
/// </summary>
public static class AvailabilitySteps
{
    public static readonly TimeZoneInfo Turkey = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    public static DateOnly Today(this MatchScenario scene) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(scene.Clock.GetUtcNow(), Turkey).DateTime);

    /// <summary>İlin ilk iki ilçesi ve bir sonraki ilin ilk ilçesi.</summary>
    public static Task<(int Home, int Neighbour, int Foreign)> DistrictsAsync(this MatchScenario scene, int provinceIndex) =>
        scene.QueryAsync(async context =>
        {
            var provinces = await context.Districts
                .GroupBy(d => d.ProvinceId)
                .Where(g => g.Count() >= 2)
                .OrderByDescending(g => g.Key)
                .Select(g => g.Key)
                .Take(provinceIndex + 1)
                .ToListAsync();
            var province = provinces[provinceIndex - 1];
            var other = provinces[provinceIndex];
            var districts = await context.Districts.Where(d => d.ProvinceId == province).OrderBy(d => d.Id).Select(d => d.Id).Take(2).ToListAsync();
            var foreign = await context.Districts.Where(d => d.ProvinceId == other).OrderBy(d => d.Id).Select(d => d.Id).FirstAsync();
            return (districts[0], districts[1], foreign);
        });

    public static async Task<(Guid UserId, string Token)> RegisterInAsync(
        this MatchScenario scene, string firstName, int districtId, string position = "Forward")
    {
        var response = await scene.Client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@test.local",
            password = "halisaha1",
            firstName,
            lastName = "Yılmaz",
            preferredPosition = position,
            skillLevel = 3,
            preferredDistrictId = districtId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return (json.RootElement.GetProperty("userId").GetGuid(), json.RootElement.GetProperty("accessToken").GetString()!);
    }

    /// <summary>İlçede, verilen yerel (Türkiye) zamanda başlayan karma maç; organizatör kadroda.</summary>
    public static async Task<Guid> CreateMatchAtAsync(
        this MatchScenario scene, string organizerToken, int districtId, DateTimeOffset startsAt, int teamSize = 7, int external = 0)
    {
        var venueId = await scene.QueryAsync(async context =>
        {
            var venue = new Venue($"Saha {Guid.NewGuid():N}", "Cd. 1", 40.98, 29.03, districtId);
            context.Venues.Add(venue);
            await context.SaveChangesAsync();
            return venue.Id;
        });
        var response = await scene.SendAsync("POST", "/api/matches", organizerToken, new
        {
            venueId, type = "Mixed", startsAt, teamSize, externalPlayerCount = external,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>Bugünden <paramref name="daysAhead"/> gün sonra, Türkiye saatiyle <paramref name="hour"/>:00 (UTC'ye çevrilmiş).</summary>
    public static DateTimeOffset At(this MatchScenario scene, int daysAhead, int hour)
    {
        var local = scene.Today().AddDays(daysAhead).ToDateTime(new TimeOnly(hour, 0));
        return new DateTimeOffset(local, Turkey.GetUtcOffset(local)).ToUniversalTime();
    }

    public static Task<HttpResponseMessage> PutAvailabilityAsync(
        this MatchScenario scene, string token, int[] days, string[] slots, string[] positions, int[] districtIds,
        string visibility = "Everyone", bool repeats = false) =>
        scene.SendAsync("PUT", "/api/me/availability", token, new
        {
            days = days.Select(d => scene.Today().AddDays(d)).ToArray(),
            slots,
            positions,
            districtIds,
            visibility,
            repeats,
        });

    public static async Task SetAvailableAsync(
        this MatchScenario scene, string token, int[] days, string[] slots, string[] positions, int[] districtIds,
        string visibility = "Everyone", bool repeats = false) =>
        Assert.Equal(HttpStatusCode.NoContent,
            (await scene.PutAvailabilityAsync(token, days, slots, positions, districtIds, visibility, repeats)).StatusCode);
}
