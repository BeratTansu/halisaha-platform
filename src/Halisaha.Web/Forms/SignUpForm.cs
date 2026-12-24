namespace Halisaha.Web.Forms;

/// <summary>Kayıt formundaki pozisyon. API'deki Position enum'uyla aynı adlar: JSON'a metin olarak gider.</summary>
public enum Position
{
    Goalkeeper = 1,
    Defender = 2,
    Midfielder = 3,
    Forward = 4,
}

/// <summary>
/// Kısa kayıt (Dilim 37; iki adımlı hâli Dilim 12'deydi): ad, soyad, e-posta, parola, ilçe ve 18 yaş onayı. Pozisyon ilk başvuruda,
/// seviye soruları Profil'de. Google'la kayıt aynı formun ad, ilçe ve onay kısmını kullanır (<see cref="ValidatePlayer"/>).
/// Bu kurallar sunucudakilerin KOPYASI ve yalnızca kolaylık için: son sözü sunucu söyler, reddi aynı alanın altına düşer.
/// Telefon kayıtta sorulmaz (API'de isteğe bağlı); formu kısa tutar.
/// </summary>
public sealed class SignUpForm
{
    // Sunucudaki sınırlarla aynı: RegisterCommandValidator (ad 50, e-posta 256) ve Identity parola ayarları.
    private const int MaxNameLength = 50;
    private const int MaxEmailLength = 256;
    private const int MinPasswordLength = 8;

    public string Email { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public int? DistrictId { get; set; }

    /// <summary>"18 yaşından büyüğüm" (Dilim 25, Karar 30-4). İşaretlenmeden kayıt isteği gitmez.</summary>
    public bool IsAdult { get; set; }

    /// <summary>Bütün form: alan adı → Türkçe mesaj. Boşsa istek gönderilir.</summary>
    public Dictionary<string, string> Validate()
    {
        var errors = ValidatePlayer();
        var email = Email.Trim();

        if (email.Length == 0)
        {
            errors[nameof(Email)] = "E-posta adresini yaz.";
        }
        else if (email.Length > MaxEmailLength || !LooksLikeEmail(email))
        {
            errors[nameof(Email)] = "Geçerli bir e-posta adresi yaz.";
        }

        if (!IsStrongEnough(Password))
        {
            errors[nameof(Password)] = PasswordRule;
        }

        return errors;
    }

    /// <summary>E-posta ve parola dışındakiler; Google'la kayıtta yalnızca bunlar sorulur.</summary>
    public Dictionary<string, string> ValidatePlayer()
    {
        var errors = new Dictionary<string, string>();
        AddNameError(errors, nameof(FirstName), FirstName, "Adını yaz.");
        AddNameError(errors, nameof(LastName), LastName, "Soyadını yaz.");
        if (DistrictId is null)
        {
            errors[nameof(DistrictId)] = "İl ve ilçeni seç.";
        }

        if (!IsAdult)
        {
            errors[nameof(IsAdult)] = AdultRule;
        }

        return errors;
    }

    public const string AdultRule = Brand.Name + " 18 yaş ve üstü içindir. Devam etmek için onayla.";

    public const string PasswordRule = "Parola en az 8 karakter olmalı; en az bir rakam ve bir küçük harf içermeli.";

    /// <summary>
    /// Sunucunun reddi: alan ve Türkçe metin; alanı olmayan red <c>""</c> anahtarında. Kayıt, Google'la kayıt ve bağlama ortak. Sunucunun
    /// İngilizce metni gösterilmez.
    /// </summary>
    public static Dictionary<string, string> ErrorsFrom(Api.ApiError? error, bool unreachable)
    {
        if (unreachable || error is null)
        {
            return new() { [""] = "Sunucuya ulaşılamadı. Bağlantını kontrol edip tekrar dene." };
        }

        var fields = new (string Field, string Text)[]
        {
            (nameof(Email), "Geçerli bir e-posta adresi yaz."),
            (nameof(Password), PasswordRule),
            (nameof(FirstName), "Bu alanı kontrol et."),
            (nameof(LastName), "Bu alanı kontrol et."),
            (nameof(IsAdult), AdultRule),
        };
        var found = fields
            .Where(f => error.HasFieldError(char.ToLowerInvariant(f.Field[0]) + f.Field[1..]))
            .ToDictionary(f => f.Field, f => f.Text);
        if (found.Count > 0)
        {
            return found;
        }

        return error.Code switch
        {
            "auth.email_taken" => new() { [nameof(Email)] = "Bu e-postayla açılmış bir hesap var." },
            "profile.district_not_found" => new() { [nameof(DistrictId)] = "Bu ilçe artık listede yok. Yeniden seç." },
            "auth.invalid_credentials" => new() { [""] = "Parola yanlış." },
            "auth.locked_out" => new() { [""] = "Çok fazla hatalı deneme. Birkaç dakika sonra tekrar dene." },
            "account.suspended" => new() { [""] = "Bu hesap askıya alınmış." },
            "auth.google_admin" => new() { [""] = "Yönetici hesabı yalnızca parolayla açılır." },
            _ when error.Status == System.Net.HttpStatusCode.TooManyRequests => new() { [""] = "Çok fazla deneme yapıldı. Biraz bekleyip tekrar dene." },
            _ => new() { [""] = "Kayıt yapılamadı. Biraz sonra tekrar dene." },
        };
    }

    /// <summary>API'ye giden gövde: RegisterRequest'in alanları.</summary>
    public object ToRequest() => new
    {
        email = Email.Trim(),
        password = Password,
        firstName = FirstName.Trim(),
        lastName = LastName.Trim(),
        preferredDistrictId = DistrictId ?? throw new InvalidOperationException("District is required."),
        isAdult = IsAdult,
    };

    // Sunucudaki FluentValidation EmailAddress ile aynı gevşeklik: tek '@', önünde ve arkasında bir şey var.
    // Daha sıkı bir kontrol sunucunun kabul ettiği bir adresi tarayıcıda reddederdi.
    private static bool LooksLikeEmail(string email)
    {
        var at = email.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at == email.LastIndexOf('@') && at < email.Length - 1 && !email.Any(char.IsWhiteSpace);
    }

    // Identity yalnızca a–z'yi küçük harf, 0–9'u rakam sayar: "ççççöö12" sunucuda küçük harfsiz sayılır.
    // Burada da aynısı; yoksa tarayıcı geçirir, sunucu reddeder.
    // Parola değiştirme (Dilim 17) aynı kuralı kullanır.
    internal static bool IsStrongEnough(string password) =>
        password.Length >= MinPasswordLength && password.Any(char.IsAsciiDigit) && password.Any(char.IsAsciiLetterLower);

    private static void AddNameError(Dictionary<string, string> errors, string field, string value, string emptyMessage)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            errors[field] = emptyMessage;
        }
        else if (trimmed.Length > MaxNameLength)
        {
            errors[field] = $"En fazla {MaxNameLength} karakter.";
        }
    }
}
