using Halisaha.Web.Api;

namespace Halisaha.Web.Forms;

/// <summary>
/// Profili düzenle (Dilim 17, karar 17-1 A): ad, soyad, pozisyon, seviye, il, ilçe; tek Kaydet, tek istek. Kurallar
/// kayıt formundakilerin aynısı ve yalnızca kolaylık için: son sözü sunucu söyler.
/// </summary>
public sealed class ProfileForm
{
    private const int MaxNameLength = 50;

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public Position? Position { get; set; }

    public int? SkillLevel { get; set; }

    public int? ProvinceId { get; set; }

    public int? DistrictId { get; set; }

    /// <summary>Sayfa açılırken kayıtlı pozisyon: değişirse kadrodaki yerle ilgili uyarı gösterilir (K2).</summary>
    public Position? SavedPosition { get; private set; }

    public bool PositionChanged => SavedPosition is not null && Position != SavedPosition;

    public static ProfileForm From(Me me)
    {
        ArgumentNullException.ThrowIfNull(me);
        var profile = me.Profile ?? throw new InvalidOperationException("Only players have a profile to edit.");
        return new ProfileForm
        {
            FirstName = me.FirstName,
            LastName = me.LastName,
            Position = profile.PreferredPosition,
            SavedPosition = profile.PreferredPosition,
            SkillLevel = profile.SkillLevel,
            ProvinceId = profile.Province.Id,
            DistrictId = profile.District.Id,
        };
    }

    /// <summary>Hatalar, alan adı → Türkçe mesaj. Boşsa istek gönderilir.</summary>
    public Dictionary<string, string> Validate()
    {
        var errors = new Dictionary<string, string>();
        AddNameError(errors, nameof(FirstName), FirstName, "Adını yaz.");
        AddNameError(errors, nameof(LastName), LastName, "Soyadını yaz.");

        if (Position is null)
        {
            errors[nameof(Position)] = "Pozisyonunu seç.";
        }

        if (SkillLevel is not (>= SignUpForm.MinSkillLevel and <= SignUpForm.MaxSkillLevel))
        {
            errors[nameof(SkillLevel)] = "Seviyeni seç (1–5).";
        }

        if (DistrictId is null)
        {
            errors[nameof(DistrictId)] = "İlçeni seç.";
        }

        return errors;
    }

    /// <summary>API'ye giden gövde: UpdateProfileRequest'in alanları.</summary>
    public object ToRequest() => new
    {
        firstName = FirstName.Trim(),
        lastName = LastName.Trim(),
        preferredPosition = Position ?? throw new InvalidOperationException("Position is required."),
        skillLevel = SkillLevel ?? throw new InvalidOperationException("Skill level is required."),
        preferredDistrictId = DistrictId ?? throw new InvalidOperationException("District is required."),
    };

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
