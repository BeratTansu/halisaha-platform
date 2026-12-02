using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Venues;
using Halisaha.Application.Authorization;
using Halisaha.Application.Commands.Venues;
using Halisaha.Application.Queries.Venues;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Sahalar (Dilim 6). Erişim politikası (Güvenlik ve KVKK dokümanı, endpoint tablosu): yazma eylemleri yalnızca
/// Admin (anonim 401, oyuncu 403); okuma giriş yapmış herkes (fallback policy, anonim 401). Controller iş kuralı
/// taşımaz: isteği command/query'ye çevirir, actor'ı token'dan verir, sonucu HTTP'ye çevirir.
/// </summary>
[ApiController]
[Route("api/venues")]
public sealed class VenuesController : ControllerBase
{
    /// <summary>Yeni saha. 201 + <c>{ id }</c> + <c>Location: /api/venues/{id}</c>. 400 şekil ya da ilçe yok.</summary>
    [HttpPost]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<VenueCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<VenueCreatedResponse>> Create(
        VenueRequest request, [FromServices] CreateVenueHandler handler, CancellationToken cancellationToken)
    {
        var venueId = await handler.HandleAsync(request.ToCreateCommand(User.GetActorId()), cancellationToken);
        return CreatedAtAction(nameof(GetById), new { venueId }, new VenueCreatedResponse(venueId));
    }

    /// <summary>Bilgileri günceller (tam güncelleme, aktiflik değişmez). 204. 400 gövde, 404 saha yok.</summary>
    [HttpPut("{venueId:int}")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        int venueId, VenueRequest request, [FromServices] UpdateVenueHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToUpdateCommand(User.GetActorId(), venueId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Pasife alır. Saha silinmez (Karar 5); DELETE değil bir eylem: istemci "siliniyor" sanmasın. İdempotent: zaten
    /// pasifse yine 204. 404 saha yok.
    /// </summary>
    [HttpPost("{venueId:int}/deactivate")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Deactivate(int venueId, [FromServices] ChangeVenueStatusHandler handler, CancellationToken cancellationToken) =>
        ChangeStatusAsync(venueId, active: false, handler, cancellationToken);

    /// <summary>Yeniden aktifleştirir. İdempotent. 404 saha yok.</summary>
    [HttpPost("{venueId:int}/activate")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Activate(int venueId, [FromServices] ChangeVenueStatusHandler handler, CancellationToken cancellationToken) =>
        ChangeStatusAsync(venueId, active: true, handler, cancellationToken);

    /// <summary>
    /// Aktif sahalar, ada göre; <c>?districtId=</c> verilirse yalnızca o ilçe. Giriş yapmış herkes (bilerek
    /// [Authorize] yok: koruma fallback policy'den).
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<VenueResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<VenueResponse>>> List(
        [FromQuery] int? districtId, [FromServices] ListVenuesHandler handler, CancellationToken cancellationToken)
    {
        var venues = await handler.HandleAsync(new ListVenuesQuery(districtId), cancellationToken);
        return Ok(venues.Select(VenueResponse.From).ToList());
    }

    /// <summary>Tek saha, pasif olsa da (eski maçlar sahasını açabilsin). 404 saha yok.</summary>
    [HttpGet("{venueId:int}")]
    [ProducesResponseType<VenueResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<VenueResponse>> GetById(
        int venueId, [FromServices] GetVenueHandler handler, CancellationToken cancellationToken) =>
        Ok(VenueResponse.From(await handler.HandleAsync(new GetVenueQuery(venueId), cancellationToken)));

    private async Task<IActionResult> ChangeStatusAsync(
        int venueId, bool active, ChangeVenueStatusHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ChangeVenueStatusCommand(User.GetActorId(), venueId, active), cancellationToken);
        return NoContent();
    }
}
