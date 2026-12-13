using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Friends;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Queries.Friends;

/// <summary>Dilim 26 (A6, B5): arkadaş değilse 404; gizliyse yalnızca ad ve puan sorgusu hiç çalışmaz; seviye 3 puandan sonra tam sayı.</summary>
public class GetFriendProfileHandlerTests
{
    private static readonly Guid Ahmet = Guid.NewGuid();
    private static readonly Guid Mert = Guid.NewGuid();
    private static readonly DateTimeOffset Since = new(2026, 11, 3, 18, 0, 0, TimeSpan.Zero);

    private readonly FakeFriendStore _friends = new(new CallLog());
    private readonly FakePlayerStatsQueries _stats = new();

    private Task<FriendProfileResult> GetAsync(Guid viewer, Guid friend) =>
        new GetFriendProfileHandler(_friends, _stats).HandleAsync(new GetFriendProfileQuery(viewer, friend), CancellationToken.None);

    private void MertIsAhmetsFriend(bool visible, int skillLevel = 3) =>
        _friends.Profiles[(Ahmet, Mert)] = new FriendProfileRow(
            Mert, "Mert K.", Since, visible, Position.Forward, Position.Midfielder, PlayingSide.Right, skillLevel, 23, 3);

    [Fact]
    public async Task NotAFriend_Is404()
    {
        var error = await Assert.ThrowsAsync<DomainException>(() => GetAsync(Ahmet, Mert));

        Assert.Equal("friend.not_found", error.Code);
    }

    [Fact]
    public async Task Hidden_GivesOnlyTheNameAndDate_AndNeverReadsTheRatings()
    {
        MertIsAhmetsFriend(visible: false);

        var profile = await GetAsync(Ahmet, Mert);

        Assert.Equal((Mert, "Mert K.", Since, (FriendProfileDetails?)null), (profile.UserId, profile.DisplayName, profile.Since, profile.Details));
        Assert.Equal(0, _stats.Calls);
    }

    [Theory]
    [InlineData(2, 4.0, null)]   // iki puan: henüz belli değil
    [InlineData(3, 4.0, 4)]      // (3·4 + 3·3) / 6 = 3,5 → 4
    [InlineData(3, 3.6, 3)]      // (3·3,6 + 3·3) / 6 = 3,3 → 3
    [InlineData(9, 5.0, 5)]
    public async Task Visible_ShowsTheLevelOnlyAfterThreeRatings(int ratingCount, double average, int? expected)
    {
        MertIsAhmetsFriend(visible: true, skillLevel: 3);
        _stats.Snapshots[Mert] = new PlayerStatsSnapshot(ratingCount, average, [], 3);

        var details = (await GetAsync(Ahmet, Mert)).Details!;

        Assert.Equal((Position.Forward, (Position?)Position.Midfielder, PlayingSide.Right, 23, 3, expected),
            (details.Position, details.SecondaryPosition, details.Side, details.Matches, details.Mvps, details.Level));
    }
}
