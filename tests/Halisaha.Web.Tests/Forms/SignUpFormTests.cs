using System.Text.Json;
using Halisaha.Web.Api;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Tests.Forms;

/// <summary>
/// Kayıt formunun tarayıcıdaki kuralları (karar 1B). Sunucunun kurallarının kopyası: daha gevşek olursa Ahmet 2. adımı
/// boşuna doldurur; daha sıkı olursa sunucunun kabul ettiği bir kaydı tarayıcı engeller. İkisi de burada sabitlenir.
/// </summary>
public sealed class SignUpFormTests
{
    private static SignUpForm ValidAccount() => new()
    {
        Email = "ahmet@example.com",
        Password = "futbol12",
        FirstName = "Ahmet",
        LastName = "Kaya",
    };

    [Fact]
    public void AValidAccount_HasNoErrors()
    {
        Assert.Empty(ValidAccount().ValidateAccount());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ahmet")]
    [InlineData("ahmet@")]
    [InlineData("@example.com")]
    [InlineData("ahmet@@example.com")]
    [InlineData("ah met@example.com")]
    public void ABadEmail_IsAnEmailError(string email)
    {
        var form = ValidAccount();
        form.Email = email;

        Assert.Equal([nameof(SignUpForm.Email)], form.ValidateAccount().Keys);
    }

    [Theory]
    [InlineData("ahmet@localhost")] // sunucu (FluentValidation EmailAddress) bunu kabul eder; tarayıcı da etmeli
    [InlineData("  ahmet@example.com  ")]
    public void WhatTheServerAccepts_TheBrowserAccepts(string email)
    {
        var form = ValidAccount();
        form.Email = email;

        Assert.Empty(form.ValidateAccount());
    }

    [Fact]
    public void AnEmailLongerThanTheColumn_IsAnError()
    {
        var form = ValidAccount();
        form.Email = new string('a', 245) + "@example.com"; // 257 karakter

        Assert.Contains(nameof(SignUpForm.Email), form.ValidateAccount().Keys);
    }

    [Theory]
    [InlineData("futb12")]   // 6 karakter
    [InlineData("futbolcu")] // rakam yok
    [InlineData("12345678")] // küçük harf yok
    [InlineData("FUTBOL12")] // büyük harf küçük harf sayılmaz
    [InlineData("ççççöö12")] // Identity yalnızca a–z'yi küçük harf sayar
    public void APasswordTheServerRejects_IsAPasswordError(string password)
    {
        var form = ValidAccount();
        form.Password = password;

        Assert.Equal(SignUpForm.PasswordRule, form.ValidateAccount()[nameof(SignUpForm.Password)]);
    }

    [Theory]
    [InlineData("futbol12")]
    [InlineData("FUTBOLa1")]
    [InlineData("şampiyon 2026")]
    public void APasswordTheServerAccepts_Passes(string password)
    {
        var form = ValidAccount();
        form.Password = password;

        Assert.Empty(form.ValidateAccount());
    }

    [Fact]
    public void BlankOrTooLongNames_AreErrors()
    {
        var form = ValidAccount();
        form.FirstName = "   ";
        form.LastName = new string('a', 51);

        var errors = form.ValidateAccount();

        Assert.Equal("Adını yaz.", errors[nameof(SignUpForm.FirstName)]);
        Assert.Equal("En fazla 50 karakter.", errors[nameof(SignUpForm.LastName)]);
    }

    [Fact]
    public void AFiftyCharacterName_Passes()
    {
        var form = ValidAccount();
        form.FirstName = new string('a', 50);

        Assert.Empty(form.ValidateAccount());
    }

    [Fact]
    public void AnEmptyPlayerStep_ReportsEveryField()
    {
        var errors = new SignUpForm().ValidatePlayer();

        Assert.Equal(
            [nameof(SignUpForm.DistrictId), nameof(SignUpForm.Position), nameof(SignUpForm.ProvinceId), nameof(SignUpForm.SkillLevel)],
            errors.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void ASkillLevelOutsideOneToFive_IsAnError(int level)
    {
        var form = new SignUpForm { Position = Position.Forward, SkillLevel = level, ProvinceId = 34, DistrictId = 439 };

        Assert.Equal([nameof(SignUpForm.SkillLevel)], form.ValidatePlayer().Keys);
    }

    [Fact]
    public void TheRequest_MatchesTheApiContract()
    {
        var form = ValidAccount();
        form.Email = "  ahmet@example.com ";
        form.FirstName = " Ahmet ";
        form.Position = Position.Forward;
        form.SkillLevel = 3;
        form.ProvinceId = 34;
        form.DistrictId = 439;

        var json = JsonSerializer.Serialize(form.ToRequest(), ApiJson.Options);

        // İl gönderilmez (API ilçeden bilir); pozisyon metin olarak gider; telefon kayıtta sorulmaz.
        Assert.Equal(
            """{"email":"ahmet@example.com","password":"futbol12","firstName":"Ahmet","lastName":"Kaya","preferredPosition":"Forward","skillLevel":3,"preferredDistrictId":439}""",
            json);
    }
}
