namespace Halisaha.Application.Abstractions.Identity;

public enum PasswordResetStatus
{
    Succeeded,

    /// <summary>
    /// Bağlantı geçersiz: süresi dolmuş, kullanılmış (parola o arada değişmiş), başka bir hesabın, bozuk ya da hesap yok.
    /// Hangisi olduğu söylenmez: kullanıcının yapacağı tek şey yeni bağlantı istemek.
    /// </summary>
    InvalidToken,

    /// <summary>Yeni parola politikaya uymuyor; ayrıntı <see cref="PasswordResetResult.Errors"/>'ta. Bağlantı geçerli kalır.</summary>
    Rejected,
}

/// <summary>Parola sıfırlamanın beklenen sonuçları (Dilim 23a). Beklenmeyenler exception olarak kalır.</summary>
public sealed class PasswordResetResult
{
    private PasswordResetResult(PasswordResetStatus status, IReadOnlyList<string> errors)
    {
        Status = status;
        Errors = errors;
    }

    public PasswordResetStatus Status { get; }

    /// <summary>Yalnızca <see cref="PasswordResetStatus.Rejected"/> için dolu.</summary>
    public IReadOnlyList<string> Errors { get; }

    public static PasswordResetResult Success { get; } = new(PasswordResetStatus.Succeeded, []);

    public static PasswordResetResult InvalidToken { get; } = new(PasswordResetStatus.InvalidToken, []);

    public static PasswordResetResult Rejected(IReadOnlyList<string> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count == 0)
        {
            throw new ArgumentException("A rejection must carry at least one error.", nameof(errors));
        }

        return new PasswordResetResult(PasswordResetStatus.Rejected, errors);
    }
}
