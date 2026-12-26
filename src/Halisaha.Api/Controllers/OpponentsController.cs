using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Squads;
using Halisaha.Application.Commands.Opponents;
using Halisaha.Application.Queries.Opponents;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Rakip bulma (Karar 42, Paket 2): ilan, teklif ve iki takımın bağlı maçı. Erişim: giriş gerekir. İlanları giriş yapan herkes görür;
/// teklifi yalnızca iki takımın yöneticileri (başkasına 404). Yazan her uçta 403 <c>squad.not_manager</c>.
/// </summary>
[ApiController]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class OpponentsController : ControllerBase
{
    /// <summary>200: ilçenin ilinde rakip arayan takımlar, ilçedekiler önce. <c>adId</c> doluysa sahası yok, <c>matchId</c> doluysa hazır.</summary>
    [HttpGet("api/opponents")]
    [ProducesResponseType<IReadOnlyList<OpponentAdResult>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<OpponentAdResult>>> Search(
        [FromQuery] int? districtId, [FromServices] SearchOpponentsHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(new SearchOpponentsQuery(User.GetActorId(), districtId), cancellationToken));

    /// <summary>200: takımın ilanları, gelen ve giden teklifleri, eski rakipleri ve teklif bağlantısı. Yalnızca yöneticiler.</summary>
    [HttpGet("api/squads/{squadId:guid}/opponents")]
    [ProducesResponseType<SquadBoardResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SquadBoardResult>> Board(
        Guid squadId, [FromServices] GetSquadBoardHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(new GetSquadBoardQuery(User.GetActorId(), squadId), cancellationToken));

    /// <summary>201 <c>{ id }</c>: ilan yayında, o günün o parçası bitene kadar. 409 aynı gün ve parça için ilan var ya da 3 ilan sınırı.</summary>
    [HttpPost("api/squads/{squadId:guid}/ads")]
    [ProducesResponseType<SquadCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SquadCreatedResponse>> PostAd(
        Guid squadId, SquadAdRequest request, [FromServices] PostSquadAdHandler handler, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created, new SquadCreatedResponse(await handler.HandleAsync(
            new PostSquadAdCommand(User.GetActorId(), squadId, request.Day, request.Slot, request.TeamSize, request.Tempo), cancellationToken)));

    /// <summary>204: ilan kapandı; bekleyen teklifler durur.</summary>
    [HttpDelete("api/squads/{squadId:guid}/ads/{adId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CloseAd(
        Guid squadId, Guid adId, [FromServices] CloseSquadAdHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new CloseSquadAdCommand(User.GetActorId(), squadId, adId), cancellationToken);
        return NoContent();
    }

    /// <summary>201 <c>{ code }</c>: "bize maç teklif et" bağlantısı; eskisi artık çalışmaz.</summary>
    [HttpPost("api/squads/{squadId:guid}/offer-code")]
    [ProducesResponseType<OfferCodeResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OfferCodeResponse>> RenewCode(
        Guid squadId, [FromServices] RenewOfferCodeHandler handler, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created, new OfferCodeResponse(
            (await handler.HandleAsync(new RenewOfferCodeCommand(User.GetActorId(), squadId, Open: true), cancellationToken))!.Value));

    /// <summary>204: teklif bağlantısı kapandı.</summary>
    [HttpDelete("api/squads/{squadId:guid}/offer-code")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CloseCode(
        Guid squadId, [FromServices] RenewOfferCodeHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RenewOfferCodeCommand(User.GetActorId(), squadId, Open: false), cancellationToken);
        return NoContent();
    }

    /// <summary>200: teklif formunun başı; hedef gönderirkenki gibi tam biri. 403 <c>squad_offer.not_reachable</c>; 404 bağlantı; 409 ilan kapandı.</summary>
    [HttpGet("api/squads/{squadId:guid}/offer-target")]
    [ProducesResponseType<OfferTargetResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OfferTargetResult>> Target(
        Guid squadId, [FromQuery] Guid? adId, [FromQuery] Guid? matchId, [FromQuery] Guid? code, [FromQuery] Guid? toSquadId,
        [FromServices] GetOfferTargetHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(
            new GetOfferTargetQuery(User.GetActorId(), squadId, new OfferTarget(adId, matchId, code, toSquadId)), cancellationToken));

    /// <summary>201 <c>{ id }</c>: teklif gitti; 48 saat ya da maça bir saat kalana kadar geçerli. 409 bekleyen teklif, 5 teklif sınırı, yakın maç, engel.</summary>
    [HttpPost("api/squads/{squadId:guid}/offers")]
    [ProducesResponseType<SquadCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SquadCreatedResponse>> Send(
        Guid squadId, OfferRequest request, [FromServices] SendOfferHandler handler, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created, new SquadCreatedResponse(await handler.HandleAsync(
            new SendOfferCommand(User.GetActorId(), squadId, request.ToTarget(), request.ToInput()), cancellationToken)));

    /// <summary>200 <c>{ matchId }</c>: iki takımın maçı açıldı ve bağlandı. 409 cevaplanmış, saat dolu, aynı kişi iki tarafta.</summary>
    [HttpPost("api/squad-offers/{offerId:guid}/accept")]
    [ProducesResponseType<OfferAcceptedResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OfferAcceptedResponse>> Accept(
        Guid offerId, [FromServices] AcceptOfferHandler handler, CancellationToken cancellationToken) =>
        Ok(new OfferAcceptedResponse(await handler.HandleAsync(new AcceptOfferCommand(User.GetActorId(), offerId), cancellationToken)));

    /// <summary>204: reddedildi; gönderen nedensiz öğrenir.</summary>
    [HttpPost("api/squad-offers/{offerId:guid}/reject")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reject(Guid offerId, [FromServices] RejectOfferHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RejectOfferCommand(User.GetActorId(), offerId), cancellationToken);
        return NoContent();
    }

    /// <summary>204: teklif geri çekildi (gönderen takımın yöneticisi).</summary>
    [HttpDelete("api/squad-offers/{offerId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Withdraw(Guid offerId, [FromServices] WithdrawOfferHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new WithdrawOfferCommand(User.GetActorId(), offerId), cancellationToken);
        return NoContent();
    }

    /// <summary>201 <c>{ id }</c>: "başka saat öner"; gelen teklif kapandı, ters yönde yenisi gitti.</summary>
    [HttpPost("api/squad-offers/{offerId:guid}/counter")]
    [ProducesResponseType<SquadCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SquadCreatedResponse>> Counter(
        Guid offerId, CounterOfferRequest request, [FromServices] CounterOfferHandler handler, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created, new SquadCreatedResponse(await handler.HandleAsync(
            new CounterOfferCommand(
                User.GetActorId(), offerId, new OfferInput(request.VenueId, request.StartsAt, request.TeamSize, request.PricePerPlayer, request.Tempo)),
            cancellationToken)));

    /// <summary>204: sahası hazır takım maçı "Rakip bul"da (<c>{ enabled }</c>). 409 karma maç ya da rakibi var.</summary>
    [HttpPut("api/matches/{matchId:guid}/seeking-opponent")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Seek(
        Guid matchId, SeekOpponentRequest request, [FromServices] SeekOpponentHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SeekOpponentCommand(User.GetActorId(), matchId, request.Enabled), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// 200: maçın rakibi, saha durumu, bekleyen değişiklik ve skor, bu maçın gözünden; 204 platformda rakibi yok. <c>organizerPhone</c> yalnızca
    /// öteki maçın organizatörüne, maç bitene kadar.
    /// </summary>
    [HttpGet("api/matches/{matchId:guid}/opponent")]
    [ProducesResponseType<PairingResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<PairingResult>> Pairing(
        Guid matchId, [FromServices] GetPairingHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(new GetPairingQuery(User.GetActorId(), matchId), cancellationToken) is { } pairing ? Ok(pairing) : NoContent();

    /// <summary>204: "sahayı tuttum". 403 <c>match.not_venue_booker</c>: sahayı öteki takım tutacak.</summary>
    [HttpPost("api/matches/{matchId:guid}/venue-booked")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmVenue(Guid matchId, [FromServices] ConfirmVenueHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ConfirmVenueCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }

    /// <summary>204: saat ya da saha değişikliği önerildi; rakip kabul edince iki maçta birden değişir. 409 onların önerisi bekliyor.</summary>
    [HttpPut("api/matches/{matchId:guid}/change")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ProposeChange(
        Guid matchId, MatchChangeRequest request, [FromServices] ProposeChangeHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ProposeChangeCommand(User.GetActorId(), matchId, request.VenueId, request.StartsAt), cancellationToken);
        return NoContent();
    }

    /// <summary>204: rakibin önerisi kabul edildi, iki maç da yeni saatinde ve sahasında.</summary>
    [HttpPost("api/matches/{matchId:guid}/change/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AcceptChange(Guid matchId, [FromServices] AnswerChangeHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new AnswerChangeCommand(User.GetActorId(), matchId, Accept: true), cancellationToken);
        return NoContent();
    }

    /// <summary>204: rakibin önerisi reddedildi ya da kendi önerimiz geri çekildi.</summary>
    [HttpDelete("api/matches/{matchId:guid}/change")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DropChange(Guid matchId, [FromServices] AnswerChangeHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new AnswerChangeCommand(User.GetActorId(), matchId, Accept: false), cancellationToken);
        return NoContent();
    }

    /// <summary>204: rakibin yazdığı skor doğru. Yanlışsa kendi skorunu <c>PUT …/score</c> ile yazarsın, bu kez onlar onaylar.</summary>
    [HttpPost("api/matches/{matchId:guid}/score/approve")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ApproveScore(Guid matchId, [FromServices] ApproveScoreHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ApproveScoreCommand(User.GetActorId(), matchId), cancellationToken);
        return NoContent();
    }
}
