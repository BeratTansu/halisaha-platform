using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Venues;
using Halisaha.Application.Authorization;
using Halisaha.Application.Commands.Venues;
using Halisaha.Application.Queries.Venues;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// "Saham listede yok" (Dilim 36c). Oyuncu önerir ve kendi önerilerini görür; karar yalnızca Admin'in. Onayın ucu yok: yönetici sahayı
/// <c>POST /api/venues</c>'a <c>suggestionId</c> ile ekleyince öneri onaylanır.
/// </summary>
[ApiController]
public sealed class VenueSuggestionsController : ControllerBase
{
    /// <summary>
    /// 201 <c>{ id }</c>. 400 <c>venue_suggestion.invalid_name</c>, <c>venue_suggestion.note_too_long</c>, <c>venue.district_not_found</c>;
    /// 403 <c>profile.required</c>; 409 <c>venue_suggestion.already_listed</c>, <c>already_suggested</c>, <c>too_many</c> (5 bekleyen).
    /// </summary>
    [HttpPost("api/venue-suggestions")]
    [ProducesResponseType<VenueSuggestionCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<VenueSuggestionCreatedResponse>> Suggest(
        SuggestVenueRequest request, [FromServices] SuggestVenueHandler handler, CancellationToken cancellationToken)
    {
        var id = await handler.HandleAsync(new SuggestVenueCommand(User.GetActorId(), request.Name, request.DistrictId, request.Note), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new VenueSuggestionCreatedResponse(id));
    }

    /// <summary>200: kendi önerilerim, en yeni üstte, en çok 20.</summary>
    [HttpGet("api/me/venue-suggestions")]
    [ProducesResponseType<IReadOnlyList<MyVenueSuggestionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<MyVenueSuggestionResponse>>> Mine(
        [FromServices] ListMyVenueSuggestionsHandler handler, CancellationToken cancellationToken)
    {
        var mine = await handler.HandleAsync(new ListMyVenueSuggestionsQuery(User.GetActorId()), cancellationToken);
        return Ok(mine.Select(MyVenueSuggestionResponse.From).ToList());
    }

    /// <summary>200: öneriler, en çok 200. <c>?status=pending</c> bekleyenler (en eski üstte), yoksa hepsi (en yeni üstte). Yalnızca admin.</summary>
    [HttpGet("api/admin/venue-suggestions")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<IReadOnlyList<AdminVenueSuggestionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AdminVenueSuggestionResponse>>> List(
        [FromServices] ListVenueSuggestionsHandler handler, CancellationToken cancellationToken, [FromQuery] string? status = null)
    {
        var listed = await handler.HandleAsync(new ListVenueSuggestionsQuery(PendingOnly: status == "pending"), cancellationToken);
        return Ok(listed.Select(AdminVenueSuggestionResponse.From).ToList());
    }

    /// <summary>200: tek öneri (saha formunu doldurmak için). 404 <c>venue_suggestion.not_found</c>. Yalnızca admin.</summary>
    [HttpGet("api/admin/venue-suggestions/{suggestionId:guid}")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<AdminVenueSuggestionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminVenueSuggestionResponse>> Get(
        Guid suggestionId, [FromServices] GetVenueSuggestionHandler handler, CancellationToken cancellationToken) =>
        Ok(AdminVenueSuggestionResponse.From(await handler.HandleAsync(new GetVenueSuggestionQuery(suggestionId), cancellationToken)));

    /// <summary>
    /// 204: öneri nedeniyle kapatıldı; önerene bildirim gitmez, listesinde nedenini görür. 400 <c>venue_suggestion.invalid_reason</c>; 404
    /// <c>venue_suggestion.not_found</c>; 409 <c>venue_suggestion.already_decided</c>. Yalnızca admin.
    /// </summary>
    [HttpPost("api/admin/venue-suggestions/{suggestionId:guid}/decline")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Decline(
        Guid suggestionId, DeclineVenueSuggestionRequest request, [FromServices] DeclineVenueSuggestionHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new DeclineVenueSuggestionCommand(User.GetActorId(), suggestionId, request.Reason), cancellationToken);
        return NoContent();
    }
}
