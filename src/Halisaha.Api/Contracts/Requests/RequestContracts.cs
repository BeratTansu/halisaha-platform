using Halisaha.Application.Queries.Requests;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Requests;

/// <summary><c>POST /api/matches/{id}/applications</c> cevabı: yeni başvurunun Id'si (geri çekmek için gerekir).</summary>
public sealed record ApplicationCreatedResponse(Guid Id);

/// <summary>
/// Organizatörün listesindeki bir başvuru: <c>{ id, player: { displayName, position, skillLevel }, appliedAt }</c>.
/// Oyuncu "Ad S.": tam ad, e-posta, telefon yok. <c>player</c> nesne: ileride alan eklemek cevabı kırmaz.
/// </summary>
public sealed record PendingApplicationResponse(Guid Id, ApplicantResponse Player, DateTimeOffset AppliedAt)
{
    public static PendingApplicationResponse From(PendingApplicationResult application) => new(
        application.RequestId,
        new ApplicantResponse(application.PlayerDisplayName, application.Position, application.SkillLevel),
        application.AppliedAt);
}

public sealed record ApplicantResponse(string DisplayName, Position Position, int SkillLevel);
