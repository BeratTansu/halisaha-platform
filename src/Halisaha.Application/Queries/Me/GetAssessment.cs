using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;

namespace Halisaha.Application.Queries.Me;

/// <summary><c>GET /api/me/assessment</c> (Dilim 22): kimin olduğu token'dan.</summary>
public sealed record GetAssessmentQuery(Guid ActorId);

/// <summary>
/// Kendi profil soruların: cevaplar, hatlar ve seviyenin hesabı (sonuç ekranı, "Soruları yeniden cevapla"nın ön dolgusu).
/// Sorgu: entity yüklenmez, tek SQL. 403 <c>profile.required</c>: oyuncu profili yok (admin) ya da hesap silinmiş.
/// </summary>
public sealed class GetAssessmentHandler(IUserQueries users)
{
    public async Task<AssessmentResult> HandleAsync(GetAssessmentQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        var snapshot = await users.GetAssessmentAsync(query.ActorId, cancellationToken) ?? throw ProfileErrors.Required();
        return AssessmentResult.From(snapshot);
    }
}
