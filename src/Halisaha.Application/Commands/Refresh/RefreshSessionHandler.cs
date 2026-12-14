using System.Text;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Microsoft.Extensions.Logging;

namespace Halisaha.Application.Commands.Refresh;

/// <summary>Yenileme isteği: tarayıcının gönderdiği refresh token (yoksa null).</summary>
public sealed record RefreshSessionCommand(string? RefreshToken)
{
    // AccessToken ile aynı kalıp: command loglanırsa token log'a düşmesin.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("RefreshToken = ***");
        return true;
    }
}

/// <summary>
/// Yenileme use case'i (Dilim 11, Karar 11 L1): refresh token'ı tüketir, aynı oturumdan yenisini ve yeni bir access
/// token verir. Kimlik ActorId'den değil token'dan gelir: access token'ın süresi dolmuşken çağrılır.
/// Sıra: (1) şekil → (2) transaction içinde kilit + kural → commit → (3) red ise 401 → (4) güncel roller → (5) token.
/// </summary>
public sealed class RefreshSessionHandler(
    IUnitOfWork unitOfWork,
    IRefreshTokenStore sessions,
    IIdentityService identity,
    IUserQueries users,
    ITokenService tokens,
    ILogger<RefreshSessionHandler> logger)
{
    public async Task<AuthResult> HandleAsync(RefreshSessionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // 1. Çerez yoksa veritabanına gidilmez.
        if (string.IsNullOrEmpty(command.RefreshToken))
        {
            throw AuthErrors.RefreshInvalid();
        }

        // 2. Kural transaction içinde ve kilit altında; red de commit edilir. 401 burada fırlatılsaydı rollback,
        //    tekrar kullanımda ailenin iptalini de geri alırdı: hırsızın eline geçen yeni token çalışmaya devam ederdi.
        RefreshTokenRotation rotation = null!;
        await unitOfWork.ExecuteInTransactionAsync(
            async ct => rotation = await sessions.RotateAsync(command.RefreshToken, ct), cancellationToken);

        // 3. Commit'ten SONRA. İstemci hep aynı 401'i görür; sebebi yalnızca log'da.
        if (rotation.Status != RefreshTokenRotationStatus.Rotated)
        {
            if (rotation.Status == RefreshTokenRotationStatus.Reused)
            {
                // Güvenlik olayı: ya token çalındı ya istemci aynı token'ı iki kez gönderdi (karar 3B'deki kilit yoksa).
                logger.LogWarning("A consumed refresh token was presented again; its session has been revoked.");
            }

            throw AuthErrors.RefreshInvalid();
        }

        // 4. Roller token'dan kopyalanmaz, her yenilemede veritabanından okunur (rol iptali en geç bir access token
        //    süresi sonra etkili). Kullanıcı silindiyse oturumları da silinir (cascade); burada yoksa yarışta silinmiştir.
        var roles = await identity.GetRolesAsync(rotation.UserId) ?? throw AuthErrors.RefreshInvalid();

        // 4b. Dilim 26 Parti 2: askı bütün oturumları kapatır; bu yalnızca yarışta (askıyla aynı anda gelen yenileme) ya da bir hatada
        //     işe yarar. İstemci her zamanki 401'i görür, giriş sayfası askıyı söyler.
        if (await users.IsSuspendedAsync(rotation.UserId, cancellationToken))
        {
            throw AuthErrors.RefreshInvalid();
        }

        // 5. Access token commit'ten sonra (login ile aynı kural).
        return new AuthResult(rotation.UserId, tokens.CreateAccessToken(rotation.UserId, roles), rotation.Token!);
    }
}
