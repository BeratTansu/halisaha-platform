using Halisaha.Application.Queries.Requests;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Api.Contracts.Requests;

/// <summary><c>POST /api/matches/{id}/applications</c> cevabı: yeni başvurunun Id'si (geri çekmek için gerekir).</summary>
public sealed record ApplicationCreatedResponse(Guid Id);

/// <summary><c>POST /api/matches/{id}/invitations</c> gövdesi: <c>{ playerId }</c> ya da <c>{ playerCode }</c>, biri.</summary>
/// <remarks><c>source</c> isteğe bağlı (Dilim 20): <c>"Suggestion"</c> ya da <c>"Search"</c>; yalnızca ölçüm için saklanır.</remarks>
public sealed record InviteRequest(Guid? PlayerId, string? PlayerCode, Halisaha.Domain.Enums.RequestSource? Source = null)
{
    public Halisaha.Application.Commands.Requests.InviteToMatchCommand ToCommand(Guid actorId, Guid matchId) =>
        new(actorId, matchId, PlayerId, PlayerCode, Source);

    // Kod kişiyi bulan anahtardır: log'a yazılmaz (diğer gövdelerdeki kişisel veri maskesiyle aynı kalıp).
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"PlayerId = {PlayerId}, HasPlayerCode = {PlayerCode is not null}, Source = {Source}");
        return true;
    }
}

/// <summary>Yeni davetin Id'si (geri çekmek için). Location yok.</summary>
public sealed record InvitationCreatedResponse(Guid Id);

/// <summary>
/// Organizatörün listesindeki bir başvuru: <c>{ id, player: { displayName, position, skillLevel, rating, reliability },
/// appliedAt }</c>. <c>type</c> (Dilim 10): <c>Application</c> ya da <c>Invitation</c> (organizatörün gönderdiği, cevap
/// bekleyen davet); <c>appliedAt</c> davette gönderilme anıdır. Oyuncu "Ad S.": tam ad, e-posta, telefon yok. <c>player</c> nesne: Dilim 9'da iki alan eklendi,
/// cevap kırılmadı. <c>rating</c> en az 3 puanla, <c>reliability</c> en az 3 maçla gelir; altında <c>null</c> (G3, G4).
/// </summary>
public sealed record PendingApplicationResponse(Guid Id, RequestType Type, ApplicantResponse Player, DateTimeOffset AppliedAt)
{
    public static PendingApplicationResponse From(PendingApplicationResult application) => new(
        application.RequestId,
        application.Type,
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
