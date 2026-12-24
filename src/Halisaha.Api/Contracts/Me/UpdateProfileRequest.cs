using Halisaha.Application.Commands.Me;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Me;

/// <summary>
/// <c>PUT /api/me/profile</c> gövdesi (Dilim 17). Alan adları kayıttakiyle aynı; kimlik token'dan, gövdede yok. E-posta
/// ve telefon burada yok. Dilim 22: <c>skillLevel</c> yerine <c>side</c> (zorunlu) ve <c>secondaryPosition</c> (yoksa null);
/// eski istemcinin gönderdiği <c>skillLevel</c> yok sayılır. <c>showMatchRecord</c> (isteğe bağlı): kadroda "12 maç · 3 kez MVP";
/// gelmezse değişmez. Dilim 26: <c>showProfileToFriends</c> (isteğe bağlı): arkadaşlarım profilimi görsün; gelmezse değişmez.
/// Dilim 33: <c>readReceipts</c> (isteğe bağlı): sohbette "görüldü" bilgisi, karşılıklı; gelmezse değişmez.
/// </summary>
public sealed record UpdateProfileRequest(
    string FirstName,
    string LastName,
    Position? PreferredPosition,
    PlayingSide? Side,
    Position? SecondaryPosition,
    int? PreferredDistrictId,
    bool? ShowMatchRecord = null,
    bool? ShowProfileToFriends = null,
    bool? ReadReceipts = null)
{
    public UpdateProfileCommand ToCommand(Guid actorId) =>
        new(actorId, FirstName, LastName, PreferredPosition, Side, SecondaryPosition, PreferredDistrictId, ShowMatchRecord, ShowProfileToFriends,
            ReadReceipts);

    // Kişi verisi ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"PreferredPosition = {PreferredPosition}, Side = {Side}, SecondaryPosition = {SecondaryPosition}, ");
        builder.Append($"PreferredDistrictId = {PreferredDistrictId}");
        return true;
    }
}
