using Halisaha.Application.Queries.GetMe;
using Halisaha.Api.Contracts.Requests;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Api.Contracts.Me;

/// <summary>
/// <c>GET /api/me</c> cevabı (L7):
/// <c>{ userId, email, firstName, lastName, phoneNumber, showPhoneOnRoster, isAdmin, profile: { preferredPosition, skillLevel,
/// district: { id, name }, province: { id, name }, rating, reliability } | null }</c>. <c>rating</c> ve <c>reliability</c>
/// (Dilim 9): kendi özetin, başvuru listesindekiyle aynı eşiklerle; altında <c>null</c>. <c>playerCode</c> (Dilim 10):
/// "HS-7K2Q-9MXA" biçiminde kendi kodun; yalnızca burada görünür, arkadaşına sen verirsin. <c>profile</c> her zaman yazılır; oyuncu profili
/// yoksa <c>null</c>. <c>isAdmin</c> (Dilim 6): istemci admin menüsünü buna göre gösterir, token'ı çözmez.
/// Dilim 22: <c>side</c>, <c>secondaryPosition</c>, <c>assessmentPending</c> ("Profilini tamamla") ve <c>attributes</c>
/// (bekliyorsa geçici: hepsi seviye). Hesabın dökümü <c>GET /api/me/assessment</c>'ta.
/// </summary>
public sealed record MeResponse(
    Guid UserId,
    string Email,
    string FirstName,
    string LastName,
    string? PhoneNumber,
    bool ShowPhoneOnRoster,
    bool IsAdmin,
    MeProfileResponse? Profile)
{
    public static MeResponse From(MeResult result) => new(
        result.UserId,
        result.Email,
        result.FirstName,
        result.LastName,
        result.PhoneNumber,
        result.ShowPhoneOnRoster,
        result.IsAdmin,
        result.Profile is { } profile
            ? new MeProfileResponse(
                profile.PreferredPosition,
                profile.SkillLevel,
                new LocationResponse(profile.District.Id, profile.District.Name),
                new LocationResponse(profile.Province.Id, profile.Province.Name),
                PlayerCodes.Display(profile.PlayerCode),
                RatingResponse.From(profile.Stats?.Rating),
                ReliabilityResponse.From(profile.Stats?.Reliability),
                profile.Side,
                profile.SecondaryPosition,
                profile.Assessment?.IsPending ?? true,
                AttributeResponse.From(profile.Assessment?.Attributes ?? []),
                new MatchRecordResponse(profile.MatchRecord.ShowOnRoster, profile.MatchRecord.Matches, profile.MatchRecord.Mvps),
                profile.ShowProfileToFriends)
            {
                Jersey = JerseyResponse.From(profile.Jersey),
                ReadReceipts = profile.ReadReceipts,
                NeedsPosition = profile.NeedsPosition,
            }
            : null)
    {
        HasPassword = result.HasPassword,
    };

    /// <summary>Dilim 37: <c>false</c> ise hesap yalnızca Google'la açılıyor.</summary>
    public bool HasPassword { get; init; }

    // Kişisel veri ToString'de görünmez (LoginRequest ile aynı kalıp).
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"UserId = {UserId}, IsAdmin = {IsAdmin}, HasProfile = {Profile is not null}");
        return true;
    }
}

public sealed record MeProfileResponse(
    Position PreferredPosition,
    int SkillLevel,
    LocationResponse District,
    LocationResponse Province,
    string PlayerCode,
    RatingResponse? Rating,
    ReliabilityResponse? Reliability,
    PlayingSide Side,
    Position? SecondaryPosition,
    bool AssessmentPending,
    IReadOnlyList<AttributeResponse> Attributes,
    MatchRecordResponse MatchRecord,
    bool ShowProfileToFriends)
{
    /// <summary>Dilim 29: <c>{ color, number }</c>; seçilmediyse <c>null</c>.</summary>
    public JerseyResponse? Jersey { get; init; }

    /// <summary>Dilim 33: sohbette "görüldü" bilgisi; karşılıklı, varsayılan açık.</summary>
    /// <summary>Dilim 37: pozisyon henüz seçilmedi (<c>preferredPosition</c> yer tutucu); ilk başvuruda sorulur.</summary>
    public bool NeedsPosition { get; init; }

    public bool ReadReceipts { get; init; }
}

/// <summary>
/// Dilim 22 (N22-8): <c>{ showOnRoster, matches, mvps }</c>. "geldi" olduğun tamamlanmış maçlar ve maçın oyuncusu seçildiğin
/// maçlar; <c>showOnRoster</c> açıksa kadroda herkes "12 maç · 3 kez MVP" görür (varsayılan kapalı).
/// </summary>
public sealed record MatchRecordResponse(bool ShowOnRoster, int Matches, int Mvps);

public sealed record LocationResponse(int Id, string Name);
