using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Me;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Players;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Giriş yapmış kullanıcının kendisi. Bilerek <c>[Authorize]</c> yok: korumayı fallback policy sağlar (her endpoint
/// varsayılan olarak giriş ister). Token yoksa ya da geçersizse istek buraya hiç ulaşmaz (401).
/// </summary>
[ApiController]
[Route("api/me")]
public sealed class MeController : ControllerBase
{
    /// <summary>
    /// 200 + MeResponse. 401 auth.unauthenticated: token yok, geçersiz ya da sahibi sistemde yok (auth sözleşmesi,
    /// Karar 11). 404 yok: bu adres her zaman var.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MeResponse>> Get([FromServices] GetMeHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetMeQuery(User.GetActorId()), cancellationToken);

        return Ok(MeResponse.From(result));
    }

    /// <summary>
    /// Birlikte oynadıklarım (Dilim 10): tamamlanmış bir maçta ikimizin de "geldi" olduğu oyuncular, en son oynanan
    /// üstte, en fazla 50. Herkes "Ad S."; seviye, özet, iletişim yok. Davet ekranının listesi. Profili olmayan için boş.
    /// </summary>
    [HttpGet("teammates")]
    [ProducesResponseType<IReadOnlyList<TeammateResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<TeammateResponse>>> Teammates(
        [FromServices] ListTeammatesHandler handler, CancellationToken cancellationToken)
    {
        var teammates = await handler.HandleAsync(new ListTeammatesQuery(User.GetActorId()), cancellationToken);
        return Ok(teammates.Select(TeammateResponse.From).ToList());
    }
}
