using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Requests;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Commands.Requests;
using Halisaha.Application.Queries.Requests;
using Halisaha.Application.Queries.Suggestions;
using Halisaha.Domain.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Bir maçın başvuruları (Dilim 8). Hepsi giriş ister (fallback policy). Kim ne yapabilir handler'da ve domain'de
/// (RequestPolicy): rol değil, kaynağın sahibi (organizatör, başvuran). Gövde yok: her şey route ve token'dan.
/// </summary>
[ApiController]
[Route("api/matches/{matchId:guid}")]
public sealed class MatchRequestsController : ControllerBase
{
    /// <summary>
    /// Maça başvurur; dolu maça da (yer açılınca organizatör kabul eder). 201 <c>{ id }</c>. 403 profil yok; 404 maç
    /// yok; 409 zaten kadroda, bekleyen istek var, daha önce reddedildi, maç açık değil ya da başlamış. Dilim 20: isteğe bağlı
    /// <c>?source=Suggestion|Search</c>, başvurunun nereden geldiği (yalnızca ölçüm); bilinmeyen ad ya da tanımsız sayı bağlamada 400 (<c>validation.failed</c>).
    /// </summary>
    [HttpPost("applications")]
    [ProducesResponseType<ApplicationCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApplicationCreatedResponse>> Apply(
        Guid matchId, [FromQuery] RequestSource? source, [FromServices] ApplyToMatchHandler handler, CancellationToken cancellationToken)
    {
        var requestId = await handler.HandleAsync(new ApplyToMatchCommand(User.GetActorId(), matchId, source), cancellationToken);

        // Tek bir isteği okuyan endpoint yok (YAGNI): Location yok, Id gövdede.
        return StatusCode(StatusCodes.Status201Created, new ApplicationCreatedResponse(requestId));
    }

    /// <summary>
    /// Organizatör bir oyuncuyu davet eder (Dilim 10): <c>{ playerId }</c> birlikte oynadıklarından biri ya da
    /// <c>{ playerCode }</c> kodunu bildiğin biri. 201 <c>{ id }</c>. 400 şekil ya da kod biçimi; 403 organizatör değil ya da
    /// birlikte oynamadığın biri (Id ile); 404 maç ya da kod yok; 409 maç açık değil/başlamış, zaten kadroda, bekleyen
    /// istek var, daha önce reddedildi, bekleyen davet sayısı boş yere ulaştı (<c>invitation.limit_reached</c>). Dilim 26: Id ile
    /// arkadaşın da davet edilebilir; aranızda engel varsa (iki yönden biri) 409 <c>invitation.unavailable</c>. Dilim 27:
    /// <c>source: "Pool"</c> ile tanımadığın biri de, bu maçın havuzunda görünüyorsa; görünmüyorsa 404 <c>player.not_found</c>, aynı
    /// müsait oyuncuya 24 saatte ikinci havuz davetin 409 <c>invitation.pool_limit</c>. Havuz daveti yalnızca <c>playerId</c> ile: kodla
    /// birlikte <c>source: "Pool"</c> 400.
    /// </summary>
    [HttpPost("invitations")]
    [ProducesResponseType<InvitationCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<InvitationCreatedResponse>> Invite(
        Guid matchId, InviteRequest request, [FromServices] InviteToMatchHandler handler, CancellationToken cancellationToken)
    {
        var invitationId = await handler.HandleAsync(request.ToCommand(User.GetActorId(), matchId), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new InvitationCreatedResponse(invitationId));
    }

    /// <summary>
    /// Davet önerisi (Dilim 20): organizatörün birlikte oynadıkları, kadroda olmayanlar ve şu an davet edilebilenler, bu maça
    /// uygunluğa göre; her birinde organizatöre gösterilebilen gerekçe. Hiçbir şey yazmaz; davet yine <c>POST …/invitations</c>.
    /// Yalnızca organizatör (403 <c>match.not_organizer</c>); 404 maç yok; 409 <c>match.not_open</c> ya da <c>match.started</c>.
    /// Dilim 26: <c>?pool=Friends</c> aday havuzu arkadaşların ("Arkadaşlarım" sekmesi); varsayılan <c>Teammates</c>.
    /// </summary>
    [HttpGet("invite-suggestions")]
    [ProducesResponseType<IReadOnlyList<InviteSuggestionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IReadOnlyList<InviteSuggestionResponse>>> InviteSuggestions(
        Guid matchId, [FromServices] SuggestInvitationsHandler handler, CancellationToken cancellationToken,
        [FromQuery] InvitePool pool = InvitePool.Teammates)
    {
        var suggestions = await handler.HandleAsync(new SuggestInvitationsQuery(User.GetActorId(), matchId, pool), cancellationToken);
        return Ok(suggestions.Select(InviteSuggestionResponse.From).ToList());
    }

    /// <summary>
    /// Dilim 27 (V2 A, "Müsait" sekmesi): bu maçın havuzu, önce "Önerilen"ler (ilin toplu ataması), sonra uyum sırası. Hiçbir şey
    /// yazmaz. Yalnızca organizatör (403 <c>match.not_organizer</c>); 404 maç yok; 409 <c>match.not_open</c> ya da <c>match.started</c>.
    /// Dakikada 30 (müsaitlik uçlarıyla aynı kota).
    /// </summary>
    [HttpGet("pool-suggestions")]
    [EnableRateLimiting(AvailabilityRateLimiting.PolicyName)]
    [ProducesResponseType<IReadOnlyList<PoolSuggestionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IReadOnlyList<PoolSuggestionResponse>>> PoolSuggestions(
        Guid matchId, [FromServices] SuggestPoolHandler handler, CancellationToken cancellationToken)
    {
        var suggestions = await handler.HandleAsync(new SuggestPoolQuery(User.GetActorId(), matchId), cancellationToken);
        return Ok(suggestions.Select(PoolSuggestionResponse.From).ToList());
    }

    /// <summary>
    /// Bekleyen başvurular ve (Dilim 10) organizatörün bekleyen davetleri, ilk gelen üstte; <c>type</c> hangisi olduğunu
    /// söyler. Yalnızca organizatör (403 <c>match.not_organizer</c>); 404 maç yok.
    /// </summary>
    [HttpGet("requests")]
    [ProducesResponseType<IReadOnlyList<PendingApplicationResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PendingApplicationResponse>>> ListPending(
        Guid matchId, [FromServices] ListPendingApplicationsHandler handler, CancellationToken cancellationToken)
    {
        var applications = await handler.HandleAsync(new ListPendingApplicationsQuery(User.GetActorId(), matchId), cancellationToken);
        return Ok(applications.Select(PendingApplicationResponse.From).ToList());
    }

    /// <summary>
    /// Alan taraf (organizatör) kabul eder: oyuncu kadroya girer. 204. 403 <c>request.not_responder</c>; 404 maç ya da bu
    /// maçta böyle bir istek yok; 409 maç dolu (istek bekler, yer açılınca tekrar denenebilir), istek kapanmış, maç açık
    /// değil ya da başlamış. Aynı anda iki kabul son yer için yarışırsa biri geçer, diğeri 409 <c>match.full</c> alır.
    /// </summary>
    [HttpPost("requests/{requestId:guid}/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Accept(
        Guid matchId, Guid requestId, [FromServices] AcceptRequestHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RespondToRequestCommand(User.GetActorId(), matchId, requestId), cancellationToken);
        return NoContent();
    }

    /// <summary>Alan taraf (organizatör) reddeder. 204. Hatalar kabul ile aynı; dolu maç reddi engellemez.</summary>
    [HttpPost("requests/{requestId:guid}/reject")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reject(
        Guid matchId, Guid requestId, [FromServices] RejectRequestHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RespondToRequestCommand(User.GetActorId(), matchId, requestId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Gönderen isteğini geri çeker. 204. 403 <c>request.not_creator</c> gönderen değil; 404 maç ya da bu maçta böyle
    /// bir istek yok; 409 istek kapanmış, maç açık değil ya da başlamış.
    /// </summary>
    [HttpPost("requests/{requestId:guid}/withdraw")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Withdraw(
        Guid matchId, Guid requestId, [FromServices] WithdrawRequestHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new WithdrawRequestCommand(User.GetActorId(), matchId, requestId), cancellationToken);
        return NoContent();
    }
}
