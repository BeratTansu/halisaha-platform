using System.Text;

namespace Halisaha.Application.Commands.CreateAdmin;

/// <summary>
/// İlk admini oluşturma komutunun girdisi (Dilim 6, karar B). Değerler HTTP isteğinden değil, sunucuda elle
/// çalıştırılan komutun ayarlarından gelir (geliştirmede user-secrets, canlıda ortam değişkeni).
/// </summary>
public sealed record CreateAdminCommand(string Email, string Password)
{
    /// <summary>Register ve Login ile aynı kural: e-posta kırpılır, parolaya dokunulmaz.</summary>
    public CreateAdminCommand Normalize() => this with
    {
        Email = Email?.Trim() ?? string.Empty,
        Password = Password ?? string.Empty,
    };

    // Otomatik ToString parolayı yazardı (RegisterCommand ile aynı kalıp).
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Email = {Email}, Password = ***");
        return true;
    }
}
