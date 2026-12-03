using Halisaha.Application.Queries.Requests;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Api.Contracts.Requests;

/// <summary><c>POST /api/matches/{id}/applications</c> cevabı: yeni başvurunun Id'si (geri çekmek için gerekir).</summary>
public sealed record ApplicationCreatedResponse(Guid Id);

/// <summary>
/// Organizatörün listesindeki bir başvuru: <c>{ id, player: { displayName, position, skillLevel, rating, reliability },
/// appliedAt }</c>. Oyuncu "Ad S.": tam ad, e-posta, telefon yok. <c>player</c> nesne: Dilim 9'da iki alan eklendi,
/// cevap kırılmadı. <c>rating</c> en az 3 puanla, <c>reliability</c> en az 3 maçla gelir; altında <c>null</c> (G3, G4).
/// </summary>
public sealed record PendingApplicationResponse(Guid Id, ApplicantResponse Player, DateTimeOffset AppliedAt)
{
    public static PendingApplicationResponse From(PendingApplicationResult application) => new(
        application.RequestId,
        new ApplicantResponse(
            application.PlayerDisplayName,
            application.Position,
            application.SkillLevel,
            RatingResponse.From(application.Stats?.Rating),
            ReliabilityResponse.From(application.Stats?.Reliability)),
        application.AppliedAt);
}

public sealed record ApplicantResponse(
    string DisplayName, Position Position, int SkillLevel, RatingResponse? Rating, ReliabilityResponse? Reliability);

/// <summary>Oyun puanı özeti: <c>{ average, count }</c>; ortalama bir ondalık.</summary>
public sealed record RatingResponse(double Average, int Count)
{
    public static RatingResponse? From(RatingSummary? rating) => rating is null ? null : new(rating.Average, rating.Count);
}

/// <summary>Güvenilirlik özeti: <c>{ present, total }</c> = "son <c>total</c> maçın <c>present</c> tanesine geldi".</summary>
public sealed record ReliabilityResponse(int Present, int Total)
{
    public static ReliabilityResponse? From(ReliabilitySummary? reliability) => reliability is null ? null : new(reliability.Present, reliability.Total);
}
