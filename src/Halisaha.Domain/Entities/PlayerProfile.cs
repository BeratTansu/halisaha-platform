using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Entities;

public class PlayerProfile
{
    public Guid UserId { get; private set; }
    public Position PreferredPosition { get; private set; } 
    public int SkillLevel { get; private set; }
    public int PreferredDistrictId { get; private set; }

    /// <summary>
    /// Oyuncu kodu (Dilim 10): saklanan biçim, 8 karakter, öneksiz. Değişmez (yenileme v2). Hesap silinince <c>null</c>
    /// (Dilim 17): kimse silinmiş oyuncuyu kodla bulamaz, davet edemez.
    /// </summary>
    public string? Code { get; private set; }

    /// <summary>
    /// Hesap silindiği (anonimleştirildiği) an (Dilim 17, K6). Profil satırı kalır: maç geçmişi ona bağlı (Restrict).
    /// Aynı zamanda KVKK yönetmeliğinin istediği işlem kaydı.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    public bool IsDeleted => DeletedAt is not null;
    public District? PreferredDistrict { get; private set; }

    private PlayerProfile() { } // EF Core

    /// <param name="code">Verilmezse rastgele üretilir. Testler ve kodu bilerek seçmek isteyen akışlar için parametre.</param>
    public PlayerProfile(Guid userId, Position position, int skillLevel, int districtId, string? code = null)
    {
        if (userId == Guid.Empty)
        {
            throw DomainException.Validation("profile.user_required", "User Id is required.");
        }
        UserId = userId;

        code ??= PlayerCodes.New();
        if (!PlayerCodes.IsValid(code))
        {
            throw new ArgumentException("Player code must come from PlayerCodes.", nameof(code));
        }

        Code = code;

        Update(position, skillLevel, districtId);
    }

    public void Update(Position position, int skillLevel, int districtId)
    {
        EnsureNotDeleted();

        if (!Enum.IsDefined(position))
        {
            throw DomainException.Validation("profile.invalid_position", "Position must be one of the defined values.");
        }

        if (skillLevel is < MatchRules.MinSkillLevel or > MatchRules.MaxSkillLevel)
        {
            throw DomainException.Validation("profile.invalid_skill_level", $"Skill level must be between {MatchRules.MinSkillLevel} and {MatchRules.MaxSkillLevel}.");
        }

        PreferredPosition = position;
        SkillLevel = skillLevel;
        PreferredDistrictId = districtId;
    }

    /// <summary>
    /// Hesap silindi (Dilim 17, K6): kod düşer, an kaydedilir. Pozisyon, seviye ve ilçe kalır (FK; kimseye gösterilmez).
    /// Bir kez olur: ikinci çağrı 409.
    /// </summary>
    public void MarkDeleted(DateTimeOffset now)
    {
        EnsureNotDeleted();
        Code = null;
        DeletedAt = now;
    }

    private void EnsureNotDeleted()
    {
        if (IsDeleted)
        {
            throw DomainException.Conflict("profile.deleted", "The account has been deleted.");
        }
    }
}