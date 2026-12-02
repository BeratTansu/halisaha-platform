using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Matches;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Queries.Matches;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Maçlar (Dilim 7). Erişim politikası (Güvenlik ve KVKK dokümanı): bütün endpoint'ler giriş ister (fallback policy,
/// anonim 401); maç açmayı profil kontrolü (handler, 403) sınırlar, rol değil (Karar 2: oyuncu = profil sahibi).
/// </summary>
[ApiController]
[Route("api/matches")]
public sealed class MatchesController : ControllerBase
{
    /// <summary>
    /// Maç açar; organizatör otomatik kadroda. 201 + <c>{ id }</c> + <c>Location</c>. 400 şekil, saha yok ya da domain
    /// kuralı (başlangıç geçmişte / 30 günden ileride, kapasite); 403 profil yok (admin); 409 saha pasif ya da
    /// dışarıdan gelen sayısı kapasiteyi aşıyor.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<MatchCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MatchCreatedResponse>> Create(
        CreateMatchRequest request, [FromServices] CreateMatchHandler handler, CancellationToken cancellationToken)
    {
        var matchId = await handler.HandleAsync(request.ToCommand(User.GetActorId()), cancellationToken);

        // Adres elle yazılmıyor, GetById'nin route'undan üretiliyor: route değişirse Location da onunla değişir.
        return CreatedAtAction(nameof(GetById), new { matchId }, new MatchCreatedResponse(matchId));
    }

    /// <summary>
    /// Tek maç; giriş yapmış herkes görür (maç ilanı herkese açık). İptal edilmiş ya da bitmiş maç da döner. 404 maç
    /// yok; Id Guid değilse route eşleşmez, yine 404.
    /// </summary>
    [HttpGet("{matchId:guid}")]
    [ProducesResponseType<MatchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MatchResponse>> GetById(
        Guid matchId, [FromServices] GetMatchHandler handler, CancellationToken cancellationToken)
    {
        var match = await handler.HandleAsync(new GetMatchQuery(matchId), cancellationToken);
        return MatchResponse.From(match);
    }
}
