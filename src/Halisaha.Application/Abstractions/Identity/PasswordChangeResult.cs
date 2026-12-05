namespace Halisaha.Application.Abstractions.Identity;

public enum PasswordChangeStatus
{
    Succeeded,

    /// <summary>Mevcut parola yanlış. Handler önce kilitli sayaçla doğruladığı için yalnızca yarışta oluşur.</summary>
    WrongPassword,

    /// <summary>Yeni parola politikaya uymuyor; ayrıntı <see cref="PasswordChangeResult.Errors"/>'ta.</summary>
    Rejected,
}

/// <summary>Parola değiştirmenin beklenen sonuçları (Dilim 17). Beklenmeyenler exception olarak kalır.</summary>
public sealed class PasswordChangeResult
{
    private PasswordChangeResult(PasswordChangeStatus status, IReadOnlyList<string> errors)
    {
        Status = status;
        Errors = errors;
    }

    public PasswordChangeStatus Status { get; }

    /// <summary>Yalnızca <see cref="PasswordChangeStatus.Rejected"/> için dolu: yeni parolanın reddedilme nedenleri.</summary>
    public IReadOnlyList<string> Errors { get; }

    public static PasswordChangeResult Success { get; } = new(PasswordChangeStatus.Succeeded, []);

    public static PasswordChangeResult WrongPassword { get; } = new(PasswordChangeStatus.WrongPassword, []);

    public static PasswordChangeResult Rejected(IReadOnlyList<string> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count == 0)
        {
            throw new ArgumentException("A rejection must carry at least one error.", nameof(errors));
        }

        return new PasswordChangeResult(PasswordChangeStatus.Rejected, errors);
    }
}
