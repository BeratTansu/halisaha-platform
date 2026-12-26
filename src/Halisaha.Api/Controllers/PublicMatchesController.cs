using Halisaha.Api.Contracts.Matches;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Queries.Matches;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Misafirin okuduğu maç uçları: paylaşılan maç (Dilim 37) ve arama. Ayrı adres ve ayrı cevap: girişli cevaba eklenen bir alan buraya
/// sızamaz. Kotaları ortak, IP başına.
/// </summary>
[ApiController]
[AllowAnonymous]
[EnableRateLimiting(PublicMatchRateLimiting.PolicyName)]
public sealed class PublicMatchesController : ControllerBase
{
    /// <summary>200: ne zaman, nerede, kaç kişi eksik; kişi bilgisi yok. 404 <c>match.not_found</c>.</summary>
    [HttpGet("api/public/matches/{matchId:guid}")]
    [ProducesResponseType<PublicMatchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PublicMatchResponse>> Get(
        Guid matchId, [FromServices] GetPublicMatchHandler handler, CancellationToken cancellationToken) =>
        Ok(PublicMatchResponse.From(await handler.HandleAsync(new GetPublicMatchQuery(matchId), cancellationToken)));

    /// <summary>
    /// Misafirin araması: <c>POST /api/matches/search</c> ile aynı gövde ve kurallar; kartlarda <c>myStatus</c>, <c>friends</c> ve
    /// <c>squad</c> yok. 400 <c>match.search_area_required</c>: profil olmadığı için konum ya da ilçe zorunlu.
    /// </summary>
    [HttpPost("api/public/matches/search")]
    [ProducesResponseType<PublicMatchSearchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PublicMatchSearchResponse>> Search(
        SearchMatchesRequest request, [FromServices] SearchMatchesHandler handler, CancellationToken cancellationToken) =>
        Ok(PublicMatchSearchResponse.From(await handler.HandleAsync(request.ToQuery(actorId: null), cancellationToken)));
}
