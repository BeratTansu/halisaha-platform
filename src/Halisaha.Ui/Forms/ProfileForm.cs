using Halisaha.Web.Api;

namespace Halisaha.Web.Forms;

/// <summary>
/// Profili düzenle (Dilim 17, karar 17-1 A): ad, soyad, mevki (Dilim 22: taraf ve isteğe bağlı ikinci mevki), il, ilçe; tek
/// Kaydet, tek istek. Seviye burada yok: profil sorularından hesaplanır (Dilim 22). Kurallar
/// kayıt formundakilerin aynısı ve yalnızca kolaylık için: son sözü sunucu söyler.
/// </summary>
public sealed class ProfileForm
{
    private const int MaxNameLength = 50;

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public Position? Position { get; set; }

    public PlayingSide Side { get; set; }

    public Position? SecondaryPosition { get; set; }

    public int? ProvinceId { get; set; }

    public int? DistrictId { get; set; }

    /// <summary>Dilim 22: kadroda "12 maç · 3 kez MVP" görünsün mü.</summary>
    public bool ShowMatchRecord { get; set; }

    /// <summary>Dilim 26 (A6): profilim arkadaşlarıma görünsün; varsayılan açık.</summary>
    public bool ShowProfileToFriends { get; set; } = true;

    /// <summary>Dilim 33: sohbette "görüldü" bilgisi; karşılıklı, varsayılan açık.</summary>
    public bool ReadReceipts { get; set; } = true;

    /// <summary>Sayfa açılırken kayıtlı pozisyon: değişirse kadrodaki yerle ilgili uyarı gösterilir (K2).</summary>
    public Position? SavedPosition { get; private set; }

    public bool PositionChanged => SavedPosition is not null && Position != SavedPosition;

    /// <summary>Birinci mevki değişince: kaleye geçen tarafsız olur, ikinci mevki aynıysa düşer (sunucunun kuralı).</summary>
    public void ChoosePosition(Position position)
    {
        Position = position;
        if (SecondaryPosition == position)
        {
            SecondaryPosition = null;
        }
    }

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
            Side = profile.Side,
            SecondaryPosition = profile.SecondaryPosition,
            ProvinceId = profile.Province.Id,
            DistrictId = profile.District.Id,
            ShowMatchRecord = profile.MatchRecord?.ShowOnRoster ?? false,
            ShowProfileToFriends = profile.ShowProfileToFriends,
            ReadReceipts = profile.ReadReceipts,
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

        if (SecondaryPosition is not null && SecondaryPosition == Position)
        {
            errors[nameof(SecondaryPosition)] = "İkinci mevki birinciden farklı olmalı.";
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
        side = Position == Forms.Position.Goalkeeper ? PlayingSide.Any : Side,
        secondaryPosition = SecondaryPosition,
        preferredDistrictId = DistrictId ?? throw new InvalidOperationException("District is required."),
        showMatchRecord = ShowMatchRecord,
        showProfileToFriends = ShowProfileToFriends,
        readReceipts = ReadReceipts,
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
