using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Oyuncu kodu (Dilim 10): biçim, alfabe, yazım toleransı ve gösterim.</summary>
public class PlayerCodesTests
{
    [Fact]
    public void New_IsEightCharactersFromTheAlphabet_WithoutConfusingOnes()
    {
        var codes = Enumerable.Range(0, 2000).Select(_ => PlayerCodes.New()).ToList();

        Assert.All(codes, code => Assert.True(PlayerCodes.IsValid(code), code));
        Assert.DoesNotContain(codes, code => code.IndexOfAny(['0', 'O', '1', 'I']) >= 0);
        Assert.Equal(codes.Count, codes.Distinct().Count()); // 2.000 kod, 1,1 trilyonluk uzay: çakışma beklenmez
        Assert.Equal(32, PlayerCodes.Alphabet.Distinct().Count());
    }

    [Theory]
    [InlineData("HS-7K2Q-9MXA")]
    [InlineData("hs-7k2q-9mxa")]
    [InlineData(" HS 7K2Q 9MXA ")]
    [InlineData("#7K2Q9MXA")]
    [InlineData("7k2q9mxa")]
    public void TryNormalize_AcceptsTheWaysPeopleTypeIt(string typed)
    {
        Assert.True(PlayerCodes.TryNormalize(typed, out var code));
        Assert.Equal("7K2Q9MXA", code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("7K2Q9MX")] // 7 karakter
    [InlineData("7K2Q9MXAB")] // 9 karakter
    [InlineData("7K2Q9MX0")] // 0 alfabede yok
    [InlineData("7K2Q9MXO")] // O alfabede yok
    [InlineData("7K2Q9MX%")]
    [InlineData("HS-7K2Q-9MXA-7K2Q-9MXA-7K2Q-9MXA-7K2Q")] // uzun girdi, işlenmeden reddedilir
    public void TryNormalize_RejectsAnythingElse(string? typed)
    {
        Assert.False(PlayerCodes.TryNormalize(typed, out var code));
        Assert.Equal(string.Empty, code);
    }

    [Fact]
    public void AnEightCharacterCodeThatStartsWithHS_IsAPlainCode_NotAPrefix()
    {
        // "HS" ancak 10 karakterde önek sayılır; kodun kendisi HS ile başlayabilir.
        Assert.True(PlayerCodes.TryNormalize("HS7K2Q9M", out var code));
        Assert.Equal("HS7K2Q9M", code);
    }

    [Fact]
    public void Display_GroupsInFours_AndReadsBackToTheSameCode()
    {
        var code = PlayerCodes.New();

        var shown = PlayerCodes.Display(code);

        Assert.Matches("^HS-[2-9A-HJ-NP-Z]{4}-[2-9A-HJ-NP-Z]{4}$", shown);
        Assert.True(PlayerCodes.TryNormalize(shown, out var back));
        Assert.Equal(code, back);
        Assert.Throws<ArgumentException>(() => PlayerCodes.Display("short"));
    }

    [Fact]
    public void AProfileGetsACode_OrKeepsAValidGivenOne_AndRefusesAnInvalidOne()
    {
        var generated = new PlayerProfile(Guid.NewGuid(), Position.Forward, 3, 1);
        var given = new PlayerProfile(Guid.NewGuid(), Position.Forward, 3, 1, "7K2Q9MXA");

        Assert.True(PlayerCodes.IsValid(generated.Code));
        Assert.Equal("7K2Q9MXA", given.Code);
        Assert.Throws<ArgumentException>(() => new PlayerProfile(Guid.NewGuid(), Position.Forward, 3, 1, "bad"));
    }
}
