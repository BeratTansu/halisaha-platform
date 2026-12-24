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
        DistrictId = 439,
        IsAdult = true,
    };

    [Fact]
    public void AValidAccount_HasNoErrors()
    {
        Assert.Empty(ValidAccount().Validate());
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

        Assert.Equal([nameof(SignUpForm.Email)], form.Validate().Keys);
    }

    [Theory]
    [InlineData("ahmet@localhost")] // sunucu (FluentValidation EmailAddress) bunu kabul eder; tarayıcı da etmeli
    [InlineData("  ahmet@example.com  ")]
    public void WhatTheServerAccepts_TheBrowserAccepts(string email)
    {
        var form = ValidAccount();
        form.Email = email;

        Assert.Empty(form.Validate());
    }

    [Fact]
    public void AnEmailLongerThanTheColumn_IsAnError()
    {
        var form = ValidAccount();
        form.Email = new string('a', 245) + "@example.com"; // 257 karakter

        Assert.Contains(nameof(SignUpForm.Email), form.Validate().Keys);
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

        Assert.Equal(SignUpForm.PasswordRule, form.Validate()[nameof(SignUpForm.Password)]);
    }

    [Theory]
    [InlineData("futbol12")]
    [InlineData("FUTBOLa1")]
    [InlineData("şampiyon 2026")]
    public void APasswordTheServerAccepts_Passes(string password)
    {
        var form = ValidAccount();
        form.Password = password;

        Assert.Empty(form.Validate());
    }

    [Fact]
    public void BlankOrTooLongNames_AreErrors()
    {
        var form = ValidAccount();
        form.FirstName = "   ";
        form.LastName = new string('a', 51);

        var errors = form.Validate();

        Assert.Equal("Adını yaz.", errors[nameof(SignUpForm.FirstName)]);
        Assert.Equal("En fazla 50 karakter.", errors[nameof(SignUpForm.LastName)]);
    }

    [Fact]
    public void AFiftyCharacterName_Passes()
    {
        var form = ValidAccount();
        form.FirstName = new string('a', 50);

        Assert.Empty(form.Validate());
    }

    [Fact]
    public void AnEmptyForm_ReportsEveryField()
    {
        Assert.Equal(
            [nameof(SignUpForm.DistrictId), nameof(SignUpForm.Email), nameof(SignUpForm.FirstName), nameof(SignUpForm.IsAdult), nameof(SignUpForm.LastName), nameof(SignUpForm.Password)],
            new SignUpForm().Validate().Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void WithGoogle_EmailAndPasswordAreNotAsked()
    {
        Assert.Equal(
            [nameof(SignUpForm.DistrictId), nameof(SignUpForm.FirstName), nameof(SignUpForm.IsAdult), nameof(SignUpForm.LastName)],
            new SignUpForm().ValidatePlayer().Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheRequest_MatchesTheApiContract()
    {
        var form = ValidAccount();
        form.Email = "  ahmet@example.com ";
        form.FirstName = " Ahmet ";

        var json = JsonSerializer.Serialize(form.ToRequest(), ApiJson.Options);

        // Kısa kayıt (Dilim 37): pozisyon, telefon ve seviye sorulmaz, il gönderilmez.
        Assert.Equal(
            """{"email":"ahmet@example.com","password":"futbol12","firstName":"Ahmet","lastName":"Kaya","preferredDistrictId":439,"isAdult":true}""",
            json);
    }
}
