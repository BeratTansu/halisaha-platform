using Halisaha.Domain.Common;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Errors;

/// <summary>Oyuncu kodu hataları (Dilim 10).</summary>
public static class PlayerErrors
{
    public static DomainException InvalidCode() =>
        DomainException.Validation("player.invalid_code", $"A player code has {PlayerCodes.Length} characters, like HS-7K2Q-9MXA.");

    /// <summary>Kodla oyuncu bulunamadı (404). Yanlış yazılmış kodla hiç var olmamış kod ayırt edilmez.</summary>
    public static DomainException NotFound() =>
        DomainException.NotFound("player.not_found", "No player has this code.");
}
