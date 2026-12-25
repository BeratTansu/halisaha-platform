using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Squads;
using Halisaha.Application.Commands.Squads;
using Halisaha.Application.Queries.Squads;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// "Takım bul" ve "Topçu arıyoruz" (Karar 42, Paket 3). Erişim: giriş gerekir. İlanı açık takımı giriş yapan herkes görür (üye listesi
/// yok); başvuruları yalnızca takımın yöneticileri (üyeye 403, başkasına 404), kendi başvurumu ben.
/// </summary>
[ApiController]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class SquadApplicationsController : ControllerBase
{
    /// <summary>200: ilçenin ilinde topçu arayan takımlar; bekleyen başvurularım ve son 14 günde birlikte oynadıklarım da burada.</summary>
    [HttpGet("api/squads/seeking")]
    [ProducesResponseType<IReadOnlyList<SeekingSquadResult>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<SeekingSquadResult>>> Search(
        [FromQuery] int? districtId, [FromServices] SearchSquadsHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(new SearchSquadsQuery(User.GetActorId(), districtId), cancellationToken));

    /// <summary>204: ilan açıldı ya da yenilendi, 30 gün. 400 mevki; 409 takım dolu.</summary>
    [HttpPut("api/squads/{squadId:guid}/player-ad")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> OpenAd(
        Guid squadId, PlayerAdRequest request, [FromServices] SeekPlayersHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SeekPlayersCommand(User.GetActorId(), squadId, request.Positions ?? []), cancellationToken);
        return NoContent();
    }

    /// <summary>204: ilan kapandı (kapalıysa da 204); bekleyen başvurular durur.</summary>
    [HttpDelete("api/squads/{squadId:guid}/player-ad")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CloseAd(Guid squadId, [FromServices] SeekPlayersHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SeekPlayersCommand(User.GetActorId(), squadId, Positions: null), cancellationToken);
        return NoContent();
    }

    /// <summary>200: ilan, bekleyen başvurular ve son 14 günde dışarıdan oynayanlar. Yalnızca yöneticiler.</summary>
    [HttpGet("api/squads/{squadId:guid}/applications")]
    [ProducesResponseType<SquadApplicationsResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SquadApplicationsResult>> Applications(
        Guid squadId, [FromServices] GetSquadApplicationsHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(new GetSquadApplicationsQuery(User.GetActorId(), squadId), cancellationToken));

    /// <summary>
    /// 201 <c>{ id, joined }</c>: başvuru gitti (14 gün); takım zaten davet etmişse doğrudan girdim. 409 ilan kapalı, bekleyen başvuru, 5
    /// başvuru sınırı, takım dolu ya da şu an başvuramazsın (nedeni söylenmez).
    /// </summary>
    [HttpPost("api/squads/{squadId:guid}/applications")]
    [ProducesResponseType<SquadAppliedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SquadAppliedResponse>> Apply(
        Guid squadId, [FromServices] ApplyToSquadHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ApplyToSquadCommand(User.GetActorId(), squadId), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new SquadAppliedResponse(result.Id, Joined: result.Id is null));
    }

    /// <summary>204: başvurumu geri aldım.</summary>
    [HttpDelete("api/me/squad-applications/{applicationId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Withdraw(
        Guid applicationId, [FromServices] WithdrawSquadApplicationHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new WithdrawSquadApplicationCommand(User.GetActorId(), applicationId), cancellationToken);
        return NoContent();
    }

    /// <summary>204: oyuncu takımda. Yalnızca yöneticiler. 409 takım dolu ya da oyuncunun 10 takımı var.</summary>
    [HttpPost("api/squads/{squadId:guid}/applications/{applicationId:guid}/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Accept(
        Guid squadId, Guid applicationId, [FromServices] AnswerSquadApplicationHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new AnswerSquadApplicationCommand(User.GetActorId(), squadId, applicationId, Accept: true), cancellationToken);
        return NoContent();
    }

    /// <summary>204: reddedildi; oyuncuya kimin reddettiği söylenmez, 30 gün yeniden başvuramaz. Yalnızca yöneticiler.</summary>
    [HttpPost("api/squads/{squadId:guid}/applications/{applicationId:guid}/reject")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reject(
        Guid squadId, Guid applicationId, [FromServices] AnswerSquadApplicationHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new AnswerSquadApplicationCommand(User.GetActorId(), squadId, applicationId, Accept: false), cancellationToken);
        return NoContent();
    }
}
