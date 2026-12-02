using FluentValidation;
using Halisaha.Application.Commands.CreateAdmin;
using Halisaha.Domain.Common;

namespace Halisaha.Api.Administration;

/// <summary>
/// İlk admini oluşturan tek seferlik komut (Dilim 6, karar B):
/// <c>dotnet run --project src/Halisaha.Api -- create-admin</c>. HTTP sunucusu açılmaz; uygulamanın kendi DI'ı
/// (aynı connection string, aynı Identity ayarları) kullanılır, iş bitince süreç çıkış koduyla kapanır.
/// E-posta ve parola yalnızca o an ayarlardan okunur: geliştirmede user-secrets (<c>Admin:Email</c>,
/// <c>Admin:Password</c>), canlıda ortam değişkeni (<c>Admin__Email</c>, <c>Admin__Password</c>). Komuttan sonra
/// parola ortamdan kaldırılır (Güvenlik ve KVKK dokümanı, canlıya çıkış listesi).
/// </summary>
internal static class CreateAdminCommandLine
{
    public const string Verb = "create-admin";
    public const string EmailKey = "Admin:Email";
    public const string PasswordKey = "Admin:Password";

    /// <summary>Admin oluşturuldu ya da zaten vardı (iki durum da istenen son hâl).</summary>
    public const int Success = 0;

    /// <summary>Ayarlar geçerli ama admin oluşturulamadı (ör. e-posta bir oyuncuya ait, parola politikaya uymuyor).</summary>
    public const int Failed = 1;

    /// <summary>E-posta ya da parola ayarı hiç yok: komut neyi oluşturacağını bilmiyor.</summary>
    public const int MissingSettings = 2;

    public static async Task<int> RunAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
    {
        var email = configuration[EmailKey];
        var password = configuration[PasswordKey];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            logger.LogError(
                "Set {EmailKey} and {PasswordKey} (Development: dotnet user-secrets; other environments: Admin__Email and Admin__Password).",
                EmailKey, PasswordKey);
            return MissingSettings;
        }

        await using var scope = services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreateAdminHandler>();

        try
        {
            var result = await handler.HandleAsync(new CreateAdminCommand(email, password), CancellationToken.None);

            // Log'a e-posta yazılmaz (kişisel veri); Id teşhis için yeterli.
            if (result.Outcome == CreateAdminOutcome.Created)
            {
                logger.LogInformation("Admin user {UserId} was created.", result.UserId);
            }
            else
            {
                logger.LogInformation("An admin already exists; nothing was changed.");
            }

            return Success;
        }
        catch (ValidationException exception)
        {
            // Mesajlar alan ve kural söyler, değeri söylemez: parola log'a düşmez.
            foreach (var error in exception.Errors)
            {
                logger.LogError("{Field}: {Message}", error.PropertyName, error.ErrorMessage);
            }

            return Failed;
        }
        catch (DomainException exception)
        {
            logger.LogError("Admin was not created: {Code} ({Message})", exception.Code, exception.Message);
            return Failed;
        }
    }
}
