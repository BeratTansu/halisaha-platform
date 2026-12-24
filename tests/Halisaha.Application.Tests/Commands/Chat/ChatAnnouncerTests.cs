using Halisaha.Application.Abstractions.Chat;
using Halisaha.Application.Commands.Chat;
using Halisaha.Application.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Halisaha.Application.Tests.Commands.Chat;

/// <summary>Sinyal (Dilim 33). Kime gittiği Api testlerinde; burada düşerse ne olduğu.</summary>
public class ChatAnnouncerTests
{
    private readonly FakeChatSignals _signals = new();

    private ChatAnnouncer Announcer => new(new FakeChatStore(), _signals, NullLogger<ChatAnnouncer>.Instance);

    /// <summary>Mesaj yazılmıştır: kullanıcı "gönderilemedi" görüp ikinci kez yazmamalı.</summary>
    [Fact]
    public async Task AFailedSignal_DoesNotFailTheRequest()
    {
        _signals.Failure = new IOException("hub");
        await Announcer.DirectChangedAsync(Guid.NewGuid(), Guid.NewGuid(), ChatChange.Message);

        // Alıcı sorgusu düşerse de (FakeChatStore desteklemiyor).
        await Announcer.MatchChangedAsync(Guid.NewGuid(), Guid.NewGuid(), ChatChange.Message);
    }

    [Fact]
    public async Task WhenNobodyIsNewlySeen_NothingIsSent()
    {
        await Announcer.MatchReadAsync(Guid.NewGuid(), []);

        Assert.Empty(_signals.Sent);
    }
}
