using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Sohbet kuralları (Dilim 32).</summary>
public class ChatPolicyTests
{
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly Guid MatchId = Guid.NewGuid();

    private static ChatMessage ToMatch(bool onRoster = true, DateTimeOffset? at = null, int sent = 0) =>
        ChatPolicy.ToMatch(Mert, MatchId, "Selam", onRoster, TestData.StartsAt, sent, at ?? TestData.Now);

    private static string Fails(Action action) => Assert.Throws<DomainException>(action).Code;

    [Theory]
    [InlineData("  Selam  ", "Selam")]
    [InlineData("iki\nsatır\tve\u0007zil", "iki satır ve zil")]
    [InlineData("<b>kalın</b>", "<b>kalın</b>")]
    public void Text_IsTrimmed_AndControlCharactersBecomeSpaces(string text, string expected) => Assert.Equal(expected, ChatPolicy.Clean(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\t ")]
    public void AnEmptyMessage_IsRefused(string? text) => Assert.Equal("chat.empty", Fails(() => ChatPolicy.Clean(text)));

    [Fact]
    public void FiveHundredCharacters_AreTheLimit()
    {
        Assert.Equal(500, ChatPolicy.Clean(new string('a', 500)).Length);
        Assert.Equal("chat.too_long", Fails(() => ChatPolicy.Clean(new string('a', 501))));
    }

    [Fact]
    public void AMessage_GoesToExactlyOnePlace()
    {
        var toMatch = ToMatch();
        var toFriend = ChatPolicy.ToFriend(Mert, Emre, "Selam", areFriends: true, 0, TestData.Now);

        Assert.Equal((MatchId, (Guid?)null), (toMatch.MatchId, toMatch.RecipientId));
        Assert.Equal(((Guid?)null, Emre), (toFriend.MatchId, toFriend.RecipientId));
    }

    [Fact]
    public void OnlyTheRoster_WritesToTheMatch() => Assert.Equal("chat.not_on_roster", Fails(() => ToMatch(onRoster: false)));

    [Fact]
    public void OnlyAFriend_IsWrittenTo() =>
        Assert.Equal("friend.not_found", Fails(() => ChatPolicy.ToFriend(Mert, Emre, "Selam", areFriends: false, 0, TestData.Now)));

    [Fact]
    public void TheMatchChat_ClosesSevenDaysAfterTheStart()
    {
        var last = TestData.StartsAt.AddDays(7);

        Assert.Equal(last, ToMatch(at: last).SentAt);
        Assert.Equal("chat.closed", Fails(() => ToMatch(at: last + TestData.Tick)));
    }

    [Fact]
    public void TheTwentyFirstMessageInAMinute_Waits()
    {
        Assert.NotNull(ToMatch(sent: 19));
        Assert.Equal("chat.too_fast", Fails(() => ToMatch(sent: 20)));
        Assert.Equal("chat.too_fast", Fails(() => ChatPolicy.ToFriend(Mert, Emre, "Selam", areFriends: true, 20, TestData.Now)));
    }
}
