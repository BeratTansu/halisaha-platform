using System.Text;

namespace Halisaha.Application.Abstractions.Identity;

/// <summary>
/// Google'ın girişten sonra söylediği (Dilim 37). <see cref="Subject"/> hesabın değişmeyen kimliği: hesap onunla bulunur, e-postayla değil.
/// </summary>
/// <param name="EmailVerified">Google bu adresi doğruladı.</param>
/// <param name="IsAuthoritative">
/// Adresin sahibi kesin: @gmail.com ya da Google Workspace alan adı. Başka bir adreste (ör. eski iş e-postası) Google onu yalnızca hesap
/// açılırken doğrulamıştır, bugün başkasının olabilir.
/// </param>
public sealed record GoogleIdentity(
    string Subject, string Email, bool EmailVerified, bool IsAuthoritative, string? FirstName, string? LastName)
{
    // Kişisel veri: ToString'de görünmez.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"EmailVerified = {EmailVerified}, IsAuthoritative = {IsAuthoritative}");
        return true;
    }
}

/// <summary>
/// Bir Google kimliğinin bizdeki karşılığı. <see cref="LinkedUserId"/>: bu Google hesabı bağlı. Değilse <see cref="EmailOwnerId"/>: aynı
/// e-postalı hesap ve o adresin onun olduğunun kanıtlanıp kanıtlanmadığı.
/// </summary>
public sealed record GoogleAccountMatch(Guid? LinkedUserId, Guid? EmailOwnerId, bool EmailOwnerConfirmed);
