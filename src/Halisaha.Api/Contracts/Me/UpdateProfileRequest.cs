using Halisaha.Application.Commands.Me;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Me;

/// <summary>
/// <c>PUT /api/me/profile</c> gövdesi (Dilim 17). Alan adları kayıttakiyle aynı; kimlik token'dan, gövdede yok. E-posta
/// ve telefon burada yok.
/// </summary>
public sealed record UpdateProfileRequest(
    string FirstName,
    string LastName,
    Position? PreferredPosition,
    int? SkillLevel,
    int? PreferredDistrictId)
{
    public UpdateProfileCommand ToCommand(Guid actorId) =>
        new(actorId, FirstName, LastName, PreferredPosition, SkillLevel, PreferredDistrictId);

    // Kişi verisi ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"PreferredPosition = {PreferredPosition}, SkillLevel = {SkillLevel}, PreferredDistrictId = {PreferredDistrictId}");
        return true;
    }
}
