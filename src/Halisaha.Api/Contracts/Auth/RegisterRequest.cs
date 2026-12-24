using Halisaha.Application.Commands.Register;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Auth;

/// <summary>
/// <c>POST /api/auth/register</c> gövdesi: HTTP sözleşmesi, use case modelinden ayrı. Alan adları
/// <see cref="RegisterCommand"/> ile birebir aynıdır; validator hataları command'ın alan adlarıyla gelir ve
/// istemcinin gönderdiği alanlarla eşleşmelidir.
/// Metin alanları nullable: HTTP'den her şey eksik gelebilir. Bu, MVC'nin non-nullable alanlara örtük
/// [Required] eklemesini de engeller; böylece isteğin şeklini tek bir yer (FluentValidation) doğrular.
/// PhoneNumber ve (Dilim 37) PreferredPosition isteğe bağlı olduğu için sonda ve varsayılan değerli: OpenAPI dokümanı varsayılanı olmayan her
/// parametreyi zorunlu gösterir (8 Kasım'da ölçüldü). JSON alanları adla eşlendiği için sıra istemciyi etkilemez.
/// Seviye yok (Dilim 22): kayıttan sonra profil sorularından hesaplanır. Eski istemcinin gönderdiği <c>skillLevel</c>
/// bilinmeyen alan olarak yok sayılır. <c>isAdult</c> (Dilim 25, Karar 30-4): "18 yaşından büyüğüm" onayı; gelmezse false ve
/// validator 400 der (alan <c>isAdult</c>).
/// </summary>
public sealed record RegisterRequest(
    string? Email,
    string? Password,
    string? FirstName,
    string? LastName,
    int PreferredDistrictId,
    Position? PreferredPosition = null,
    string? PhoneNumber = null,
    bool IsAdult = false)
{
    // Command constructor parametreli: command'a eklenen yeni bir alan burada derleme hatası verir.
    // Eksik metinler boş string olur; validator "boş olamaz" der.
    public RegisterCommand ToCommand() => new(
        Email ?? string.Empty,
        Password ?? string.Empty,
        FirstName ?? string.Empty,
        LastName ?? string.Empty,
        PhoneNumber,
        PreferredPosition,
        PreferredDistrictId,
        IsAdult);

    // MVC action argümanlarını Trace seviyesinde ToString ile loglar (ControllerActionInvoker; 6 Kasım'da
    // LoginEndpointTests'teki log testiyle görüldü). Bu yüzden parola gibi kişisel veriler de maskelenir: log'a
    // kişisel veri yazılmaz. Yalnızca kişisel olmayan alanlar görünür.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Email = ***, Password = ***, FirstName = ***, LastName = ***, PhoneNumber = ***, ");
        builder.Append($"PreferredPosition = {PreferredPosition}, ");
        builder.Append($"PreferredDistrictId = {PreferredDistrictId}, IsAdult = {IsAdult}");
        return true;
    }
}
