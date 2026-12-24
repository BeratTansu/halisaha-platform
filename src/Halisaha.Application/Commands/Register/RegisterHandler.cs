using FluentValidation;
using FluentValidation.Results;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Login;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Commands.Register;

/// <summary>
/// Register use case'i: kullanıcı (Identity) + oyuncu profili, tek transaction'da. Yalnızca Application port'larını
/// ve Domain'i bilir. Sıranın her adımı bir kurala dayanır; adımların yerini değiştirmek bir kuralı bozar.
/// </summary>
public sealed class RegisterHandler(
    IValidator<RegisterCommand> validator,
    ILocationQueries locations,
    IIdentityService identity,
    IPlayerProfileRepository profiles,
    IUnitOfWork unitOfWork,
    IRefreshTokenStore sessions,
    ITokenService tokenService,
    TimeProvider timeProvider)
{
    public async Task<AuthResult> HandleAsync(RegisterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // 1. Önce normalize, sonra doğrula: doğrulanan değer saklanacak değerdir.
        var normalized = command.Normalize();

        // 2. İsteğin şekli (400). Hata önceliği: Shape önce gelir.
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);

        // 3. İlçe var mı: transaction DIŞINDA. Transaction gereksiz yere açılmaz; ilçeler silinmediği için
        //    kontrol ile insert arasında yarış yoktur. Böylece 23503 normal akışta oluşmaz.
        if (!await locations.DistrictExistsAsync(normalized.PreferredDistrictId, cancellationToken))
        {
            throw ProfileErrors.DistrictNotFound();
        }

        // 4-5. Id'yi handler üretir; aynı Id Identity kullanıcısına (Id ve UserName) ve profile gider.
        //      Profil, parola hash'lenmeden ve DB'ye yazılmadan önce oluşturulur: domain kuralları (pozisyon) bedava
        //      yerde reddedilir. Seviye sorulmaz (Dilim 22): profil soruları cevaplanana kadar geçici.
        var userId = Guid.NewGuid();
        var profile = normalized.PreferredPosition is { } position
            ? new PlayerProfile(userId, position, normalized.PreferredDistrictId)
            : PlayerProfile.WithoutPosition(userId, normalized.PreferredDistrictId);

        // Karar 30-4: onay anı saklanır (beyanın kanıtı); validator onaysız kaydı zaten reddetti.
        var now = timeProvider.GetUtcNow();
        var newUser = new NewIdentityUser(
            userId,
            normalized.Email,
            normalized.FirstName,
            normalized.LastName,
            normalized.PhoneNumber,
            now,
            AdultConfirmedAt: now);

        // 6. Tek transaction: Identity'nin kendi SaveChanges'i de bu transaction'ın içinde kalır; profil ve oturum
        //    (Dilim 11) eklendikten sonra UoW kaydeder ve commit eder. Herhangi bir hata üçünü birlikte geri alır:
        //    kullanıcısı olmayan oturum ya da oturumu olmayan yeni kullanıcı kalmaz.
        //    Yarışta 23505 (EmailIndex) UoW'de auth.email_taken'a çevrilir.
        IssuedRefreshToken refreshToken = null!;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var result = await identity.CreateUserAsync(newUser, normalized.Password);

            switch (result.Status)
            {
                case IdentityCreationStatus.Succeeded:
                    break;
                case IdentityCreationStatus.EmailTaken:
                    throw AuthErrors.EmailTaken();                          // 409
                case IdentityCreationStatus.Rejected:
                    throw ToValidationException(result.Errors);             // 400, validator ile aynı biçim
                default:
                    throw new InvalidOperationException($"Unknown identity creation status '{result.Status}'.");
            }

            profiles.Add(profile);
            refreshToken = await sessions.StartSessionAsync(userId, ct);
        }, cancellationToken);

        // 7. Token commit'ten SONRA ve transaction dışında üretilir: önce kayıt kalıcı olur, sonra dışarı token verilir.
        //    Commit başarısız olursa buraya hiç gelinmez, var olmayan bir kullanıcıya token üretilmez.
        //    Yeni kullanıcının rolü yoktur (Register rol atamaz, Karar 2): token'a rol yazılmaz.
        return new AuthResult(userId, tokenService.CreateAccessToken(userId, roles: []), refreshToken);
    }

    // Identity'nin reddi, validator'ın hatalarıyla aynı biçimde (ValidationException, command'ın alan adları)
    // döner; istemci hatanın hangi katmandan geldiğini bilmez.
    private static ValidationException ToValidationException(IReadOnlyList<IdentityFieldError> errors) =>
        new(errors.Select(e => new ValidationFailure(FieldName(e.Field), e.Message)));

    private static string FieldName(IdentityField field) => field switch
    {
        IdentityField.Email => nameof(RegisterCommand.Email),
        IdentityField.Password => nameof(RegisterCommand.Password),
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown identity field."),
    };
}
