using FluentValidation;
using FluentValidation.Results;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Authorization;
using Halisaha.Application.Errors;

namespace Halisaha.Application.Commands.CreateAdmin;

/// <summary>
/// İlk admini oluşturur (Dilim 6, karar B: tek seferlik komut, uygulama açılışında seed değil). Tekrar
/// çalıştırmak güvenlidir: admin varsa hiçbir şey yazmaz. Admin'in oyuncu profili yoktur (Karar 2): bu yüzden
/// PlayerProfile oluşturulmaz ve admin veritabanı seviyesinde maça karışamaz (Karar 10).
/// </summary>
public sealed class CreateAdminHandler(
    IValidator<CreateAdminCommand> validator,
    IIdentityService identity,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    // Admin'in adı hiçbir ekranda görünmüyor (G5); ApplicationUser alanları zorunlu olduğu için sabit bir değer.
    public const string FirstName = "Platform";
    public const string LastName = "Admin";

    public async Task<CreateAdminResult> HandleAsync(CreateAdminCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // 1. Önce normalize, sonra doğrula (Register ve Login ile aynı sıra).
        var normalized = command.Normalize();
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);

        // 2. Admin varsa dur: komut ikinci kez çalıştırılırsa ikinci bir admin açılmaz, var olana dokunulmaz.
        //    Transaction dışında: yalnızca okur. Aynı anda iki komut çalışırsa ikisi de "yok" görebilir;
        //    komut elle ve bir kez çalıştırıldığı için kabul edilen risk.
        if (await identity.AnyUserInRoleAsync(Roles.Admin))
        {
            return new CreateAdminResult(CreateAdminOutcome.AlreadyExists, UserId: null);
        }

        var userId = Guid.NewGuid();
        var newUser = new NewIdentityUser(
            userId, normalized.Email, FirstName, LastName, PhoneNumber: null, timeProvider.GetUtcNow());

        // 3. Tek transaction: rol, kullanıcı ve rol ataması birlikte yazılır ya da hiçbiri yazılmaz. Ör. e-posta bir
        //    oyuncuya aitse rol tablosunda da yarım iş kalmaz.
        await unitOfWork.ExecuteInTransactionAsync(async _ =>
        {
            await identity.EnsureRoleExistsAsync(Roles.Admin);

            var result = await identity.CreateUserAsync(newUser, normalized.Password);
            switch (result.Status)
            {
                case IdentityCreationStatus.Succeeded:
                    break;
                case IdentityCreationStatus.EmailTaken:
                    // Var olan bir oyuncu admin YAPILMAZ: admin'in profili olmamalı (Karar 2). Başka e-posta gerekir.
                    throw AuthErrors.EmailTaken();
                case IdentityCreationStatus.Rejected:
                    throw new ValidationException(result.Errors.Select(e => new ValidationFailure(
                        e.Field == IdentityField.Password ? nameof(CreateAdminCommand.Password) : nameof(CreateAdminCommand.Email),
                        e.Message)));
                default:
                    throw new InvalidOperationException($"Unknown identity creation status '{result.Status}'.");
            }

            await identity.AddToRoleAsync(userId, Roles.Admin);
        }, cancellationToken);

        return new CreateAdminResult(CreateAdminOutcome.Created, userId);
    }
}
