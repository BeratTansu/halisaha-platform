using Halisaha.Api.Contracts.Players;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Queries.Players;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Oyuncular (Dilim 10). Liste ya da isimle arama YOK (G1, veri minimizasyonu); yalnızca kodla tam eşleşme. Giriş ister
/// (fallback policy).
/// </summary>
[ApiController]
[Route("api/players")]
public sealed class PlayersController : ControllerBase
{
    /// <summary>
    /// Kodla tek oyuncu: <c>{ playerId, displayName, position }</c>. Kod "HS-7K2Q-9MXA", "7k2q9mxa" ya da "#7K2Q9MXA"
    /// biçiminde yazılabilir. 400 <c>player.invalid_code</c>; 404 <c>player.not_found</c>; 429 IP başına dakikada 20'den fazla.
    /// </summary>
    [HttpGet("by-code/{code}")]
    [EnableRateLimiting(PlayerCodeRateLimiting.PolicyName)]
    [ProducesResponseType<PlayerLookupResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PlayerLookupResponse>> FindByCode(
        string code, [FromServices] FindPlayerByCodeHandler handler, CancellationToken cancellationToken) =>
        PlayerLookupResponse.From(await handler.HandleAsync(new FindPlayerByCodeQuery(code), cancellationToken));
}
