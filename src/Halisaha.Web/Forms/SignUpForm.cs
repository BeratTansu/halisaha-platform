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
/// İki adımlı kayıt (Dilim 12, karar 1B). Adım 1 hesap (e-posta, parola, ad, soyad), adım 2 oyuncu (pozisyon, il, ilçe).
/// Seviye sorulmaz (Dilim 22): kayıttan sonra profil sorularından hesaplanır. Sunucu tek istekle kaydeder; adım 1 tarayıcıda denetlenir ki Ahmet yanlış e-postayla 2. adımı
/// boşuna doldurmasın.
/// Bu kurallar sunucudakilerin KOPYASI ve yalnızca kolaylık için: son sözü sunucu söyler. Parola politikası bir gün
/// değişir de burası unutulursa sunucunun hatası yine adım 1'deki parola alanına düşer, yanlış hesap açılmaz.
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

    public Position? Position { get; set; }

    public int? ProvinceId { get; set; }

    public int? DistrictId { get; set; }

    /// <summary>"18 yaşından büyüğüm" (Dilim 25, Karar 30-4). İşaretlenmeden kayıt isteği gitmez.</summary>
    public bool IsAdult { get; set; }

    /// <summary>Adım 1'in hataları, alan adı → Türkçe mesaj. Boşsa 2. adıma geçilir.</summary>
    public Dictionary<string, string> ValidateAccount()
    {
        var errors = new Dictionary<string, string>();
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

        AddNameError(errors, nameof(FirstName), FirstName, "Adını yaz.");
        AddNameError(errors, nameof(LastName), LastName, "Soyadını yaz.");
        return errors;
    }

    /// <summary>Adım 2'nin hataları. Boşsa kayıt isteği gönderilir.</summary>
    public Dictionary<string, string> ValidatePlayer()
    {
        var errors = new Dictionary<string, string>();
        if (Position is null)
        {
            errors[nameof(Position)] = "Pozisyonunu seç.";
        }

        if (ProvinceId is null)
        {
            errors[nameof(ProvinceId)] = "İlini seç.";
        }

        if (DistrictId is null)
        {
            errors[nameof(DistrictId)] = "İlçeni seç.";
        }

        if (!IsAdult)
        {
            errors[nameof(IsAdult)] = AdultRule;
        }

        return errors;
    }

    public const string AdultRule = Brand.Name + " 18 yaş ve üstü içindir. Devam etmek için onayla.";

    public const string PasswordRule = "Parola en az 8 karakter olmalı; en az bir rakam ve bir küçük harf içermeli.";

    /// <summary>API'ye giden gövde: RegisterRequest'in alanları.</summary>
    public object ToRequest() => new
    {
        email = Email.Trim(),
        password = Password,
        firstName = FirstName.Trim(),
        lastName = LastName.Trim(),
        preferredPosition = Position ?? throw new InvalidOperationException("Position is required."),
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
