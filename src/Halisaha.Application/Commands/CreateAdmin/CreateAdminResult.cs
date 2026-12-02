namespace Halisaha.Application.Commands.CreateAdmin;

public enum CreateAdminOutcome
{
    /// <summary>Admin yoktu; kullanıcı oluşturuldu ve Admin rolü verildi.</summary>
    Created,

    /// <summary>Zaten en az bir admin var; hiçbir şey yazılmadı.</summary>
    AlreadyExists,
}

/// <summary><see cref="UserId"/> yalnızca <see cref="CreateAdminOutcome.Created"/> için dolu.</summary>
public sealed record CreateAdminResult(CreateAdminOutcome Outcome, Guid? UserId);
