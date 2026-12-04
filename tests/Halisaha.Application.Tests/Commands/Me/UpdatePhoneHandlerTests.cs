using FluentValidation;
using Halisaha.Application.Commands.Me;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;

namespace Halisaha.Application.Tests.Commands.Me;

/// <summary>G2 (Dilim 14): telefon ve "kadroma göster". Şekil validator'da, yazma tek komutta (store).</summary>
public class UpdatePhoneHandlerTests
{
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    private readonly FakeContactSettingsStore _store = new();

    private UpdatePhoneHandler Handler => new(new UpdatePhoneCommandValidator(), _store);

    [Fact]
    public async Task NumberAndSwitch_AreWrittenTogether_Trimmed()
    {
        await Handler.HandleAsync(new UpdatePhoneCommand(Mert, "  0532 418 27 17 ", true), CancellationToken.None);

        Assert.Equal((Mert, "0532 418 27 17", true), _store.Received);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EmptyNumber_DeletesIt_WithTheSwitchOff(string? phone)
    {
        await Handler.HandleAsync(new UpdatePhoneCommand(Mert, phone, false), CancellationToken.None);

        Assert.Equal((Mert, (string?)null, false), _store.Received);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task ShowWithoutANumber_Is400_OnShowOnRoster_AndNothingIsWritten(string? phone)
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            Handler.HandleAsync(new UpdatePhoneCommand(Mert, phone, true), CancellationToken.None));

        Assert.Equal(nameof(UpdatePhoneCommand.ShowOnRoster), Assert.Single(exception.Errors).PropertyName);
        Assert.Null(_store.Received);
    }

    [Fact]
    public async Task MissingSwitch_Is400_NotSilentlyOff()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            Handler.HandleAsync(new UpdatePhoneCommand(Mert, "0532 418 27 17", null), CancellationToken.None));

        Assert.Equal(nameof(UpdatePhoneCommand.ShowOnRoster), Assert.Single(exception.Errors).PropertyName);
        Assert.Null(_store.Received);
    }

    [Theory]
    [InlineData("0532-418")] // tire yok: kayıttaki kuralla aynı
    [InlineData("++90 532")]
    [InlineData("+")]
    [InlineData("0532 418 27 17 0532 4")] // 21 karakter
    public async Task BadNumber_Is400_OnPhoneNumber(string phone)
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            Handler.HandleAsync(new UpdatePhoneCommand(Mert, phone, false), CancellationToken.None));

        Assert.Equal(nameof(UpdatePhoneCommand.PhoneNumber), Assert.Single(exception.Errors).PropertyName);
        Assert.Null(_store.Received);
    }

    [Fact]
    public async Task TwentyCharacters_IsTheLongestAccepted()
    {
        await Handler.HandleAsync(new UpdatePhoneCommand(Mert, "+90 532 418 27 17 00", true), CancellationToken.None);

        Assert.Equal(20, _store.Received!.Value.PhoneNumber!.Length);
    }

    [Fact]
    public async Task UserGone_Is401()
    {
        _store.UserExists = false;

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Handler.HandleAsync(new UpdatePhoneCommand(Mert, null, false), CancellationToken.None));

        Assert.Equal("auth.unauthenticated", exception.Code);
    }

    [Fact]
    public async Task EmptyActor_IsAProgrammingError() =>
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Handler.HandleAsync(new UpdatePhoneCommand(Guid.Empty, null, false), CancellationToken.None));

    [Fact]
    public void Command_ToString_DoesNotRevealTheNumber() =>
        Assert.DoesNotContain("418", new UpdatePhoneCommand(Mert, "0532 418 27 17", true).ToString());
}
