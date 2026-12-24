using Halisaha.Api.Contracts.Matches;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Queries.Matches;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>Girişsiz okunan tek maç ucu (Dilim 37). Ayrı adres ve ayrı sorgu: girişli cevaba eklenen bir alan buraya sızamaz.</summary>
[ApiController]
[AllowAnonymous]
public sealed class PublicMatchesController : ControllerBase
{
    /// <summary>200: ne zaman, nerede, kaç kişi eksik; kişi bilgisi yok. 404 <c>match.not_found</c>. IP başına kota (davet bağlantısıyla ortak).</summary>
    [HttpGet("api/public/matches/{matchId:guid}")]
    [EnableRateLimiting(FriendLinkRateLimiting.PolicyName)]
    [ProducesResponseType<PublicMatchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PublicMatchResponse>> Get(
        Guid matchId, [FromServices] GetPublicMatchHandler handler, CancellationToken cancellationToken) =>
        Ok(PublicMatchResponse.From(await handler.HandleAsync(new GetPublicMatchQuery(matchId), cancellationToken)));
}
