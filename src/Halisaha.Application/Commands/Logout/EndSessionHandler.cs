using System.Text;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Commands.Logout;

/// <summary>Çıkış isteği: tarayıcının gönderdiği refresh token (yoksa null).</summary>
public sealed record EndSessionCommand(string? RefreshToken)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("RefreshToken = ***");
        return true;
    }
}

/// <summary>
/// Çıkış use case'i (Dilim 11, Karar 11 L1: logout'ta iptal). Bu cihazın oturumunu (refresh token ailesini) iptal eder;
/// diğer cihazlardaki oturumlar sürer ("tüm cihazlardan çık" v2). Hata vermez: çerez yoksa, token bilinmiyorsa ya da
/// oturum zaten bittiyse de çıkış başarılıdır. Kullanıcı zaten çıkmak istiyor, ona "çıkamadın" demenin anlamı yok.
/// Bilinen sınır: elde kalan access token süresi dolana kadar (en fazla 15 dk) geçerlidir; istemci onu bellekten atar.
/// </summary>
public sealed class EndSessionHandler(IUnitOfWork unitOfWork, IRefreshTokenStore sessions)
{
    public async Task HandleAsync(EndSessionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrEmpty(command.RefreshToken))
        {
            return;
        }

        await unitOfWork.ExecuteInTransactionAsync(
            ct => sessions.EndSessionAsync(command.RefreshToken, ct), cancellationToken);
    }
}
