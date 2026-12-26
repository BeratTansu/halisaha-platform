using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Squads;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Authorization;
using Halisaha.Application.Commands.Squads;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Queries.Squads;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Kalıcı takım (Karar 42). Erişim: giriş gerekir (fallback policy), tek istisna bağlantı önizlemesi. Takımı yalnızca üyesi görür; üye
/// olmayana 404 (var olup olmadığı sızmaz). Kaptan ve yardımcı ayrımı domain'de: 403 <c>squad.not_manager</c>, <c>squad.not_captain</c>.
/// Oyuncu Id'leri yalnızca yöneticilere döner. Kodda <c>Squad</c>, çünkü <c>Team</c> bir maçın A/B yarısı.
/// </summary>
[ApiController]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class SquadsController : ControllerBase
{
    /// <summary>200: ana sayfa; sıradaki maçım ve benden cevap bekleyenler.</summary>
    [HttpGet("api/me/home")]
    [ProducesResponseType<HomeResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult<HomeResult>> Home([FromServices] GetHomeHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(new GetHomeQuery(User.GetActorId()), cancellationToken));

    /// <summary>200 <c>{ squads, invitations }</c>: takımlarım ve bana gelen açık davetler.</summary>
    [HttpGet("api/me/squads")]
    [ProducesResponseType<MySquadsResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MySquadsResult>> Mine([FromServices] ListMySquadsHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(new ListMySquadsQuery(User.GetActorId()), cancellationToken));

    /// <summary>204: takıma girdim. 404 davet yok, süresi dolmuş ya da başkasının; 409 takım dolu ya da 10 takım sınırı.</summary>
    [HttpPost("api/me/squad-invitations/{invitationId:guid}/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AcceptInvitation(
        Guid invitationId, [FromServices] AnswerSquadInvitationHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new AnswerSquadInvitationCommand(User.GetActorId(), invitationId, Accept: true), cancellationToken);
        return NoContent();
    }

    /// <summary>204: reddettim; davet edene haber gitmez.</summary>
    [HttpPost("api/me/squad-invitations/{invitationId:guid}/reject")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RejectInvitation(
        Guid invitationId, [FromServices] AnswerSquadInvitationHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new AnswerSquadInvitationCommand(User.GetActorId(), invitationId, Accept: false), cancellationToken);
        return NoContent();
    }

    /// <summary>201 <c>{ id }</c>: takım kuruldu, kaptan benim. 400 ad (3–24), renk, tempo, ilçe; 403 profil yok; 409 10 üyelik ya da 3 kaptanlık.</summary>
    [HttpPost("api/squads")]
    [ProducesResponseType<SquadCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SquadCreatedResponse>> Create(
        SquadRequest request, [FromServices] CreateSquadHandler handler, CancellationToken cancellationToken)
    {
        var id = await handler.HandleAsync(
            new CreateSquadCommand(User.GetActorId(), request.Name, request.DistrictId, request.Color, request.Tempo), cancellationToken);
        return CreatedAtAction(nameof(Get), new { squadId = id }, new SquadCreatedResponse(id));
    }

    /// <summary>200: takım sayfası, yalnızca üyesine. <c>members[].playerId</c> ve <c>invitations</c> yalnızca yöneticilere dolu.</summary>
    [HttpGet("api/squads/{squadId:guid}")]
    [ProducesResponseType<SquadDetailResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SquadDetailResult>> Get(Guid squadId, [FromServices] GetSquadHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(new GetSquadQuery(User.GetActorId(), squadId), cancellationToken));

    /// <summary>204: ad, ilçe, renk ve tempo değişti (tam güncelleme). Yalnızca kaptan.</summary>
    [HttpPut("api/squads/{squadId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Edit(
        Guid squadId, SquadRequest request, [FromServices] EditSquadHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(
            new EditSquadCommand(User.GetActorId(), squadId, request.Name, request.DistrictId, request.Color, request.Tempo), cancellationToken);
        return NoContent();
    }

    /// <summary>204: takım kapandı. Yalnızca kaptan; 409 <c>squad.has_upcoming_match</c>.</summary>
    [HttpPost("api/squads/{squadId:guid}/close")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Close(Guid squadId, [FromServices] CloseSquadHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new CloseSquadCommand(User.GetActorId(), squadId), cancellationToken);
        return NoContent();
    }

    /// <summary>204: ayrıldım; yaklaşan takım maçlarının kadrosundan da çıktım. 409 kaptan önce devreder.</summary>
    [HttpPost("api/squads/{squadId:guid}/leave")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Leave(Guid squadId, [FromServices] LeaveSquadHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new LeaveSquadCommand(User.GetActorId(), squadId), cancellationToken);
        return NoContent();
    }

    /// <summary>204: üye çıkarıldı; bağlantıyla geri giremez. Yalnızca kaptan.</summary>
    [HttpDelete("api/squads/{squadId:guid}/members/{playerId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveMember(
        Guid squadId, Guid playerId, [FromServices] RemoveSquadMemberHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RemoveSquadMemberCommand(User.GetActorId(), squadId, playerId), cancellationToken);
        return NoContent();
    }

    /// <summary>204: yardımcı yapıldı ya da bırakıldı (<c>{ enabled }</c>). Yalnızca kaptan; en çok 2 yardımcı (409).</summary>
    [HttpPut("api/squads/{squadId:guid}/members/{playerId:guid}/deputy")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetDeputy(
        Guid squadId, Guid playerId, DeputyRequest request, [FromServices] SetDeputyHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new SetDeputyCommand(User.GetActorId(), squadId, playerId, request.Enabled), cancellationToken);
        return NoContent();
    }

    /// <summary>204: kaptanlık devredildi, eski kaptan üye olarak kaldı. 409 yeni kaptanın 3 kaptanlığı var.</summary>
    [HttpPost("api/squads/{squadId:guid}/captain")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Transfer(
        Guid squadId, SquadPlayerRequest request, [FromServices] TransferCaptaincyHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new TransferCaptaincyCommand(User.GetActorId(), squadId, request.PlayerId), cancellationToken);
        return NoContent();
    }

    /// <summary>200 <c>{ token, expiresAt, joinedCount }</c>: etkin bağlantı; 204 yok. Yalnızca yöneticiler.</summary>
    [HttpGet("api/squads/{squadId:guid}/link")]
    [ProducesResponseType<SquadLinkResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SquadLinkResult>> GetLink(
        Guid squadId, [FromServices] GetSquadLinkHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(new GetSquadLinkQuery(User.GetActorId(), squadId), cancellationToken) is { } link ? Ok(link) : NoContent();

    /// <summary>201: yeni bağlantı (7 gün); eskisi artık çalışmaz.</summary>
    [HttpPost("api/squads/{squadId:guid}/link")]
    [ProducesResponseType<SquadLinkResult>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SquadLinkResult>> CreateLink(
        Guid squadId, [FromServices] CreateSquadLinkHandler handler, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created, await handler.HandleAsync(new CreateSquadLinkCommand(User.GetActorId(), squadId), cancellationToken));

    /// <summary>204: bağlantı iptal (yoksa da 204).</summary>
    [HttpDelete("api/squads/{squadId:guid}/link")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeLink(Guid squadId, [FromServices] RevokeSquadLinkHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RevokeSquadLinkCommand(User.GetActorId(), squadId), cancellationToken);
        return NoContent();
    }

    /// <summary>201 <c>{ id, joined }</c>: davet gitti (30 gün); kişi zaten başvurmuşsa doğrudan girdi. Yalnızca yöneticiler. 403 tanımadığın birinin Id'si; 409 zaten üye, davetli ya da takım dolu.</summary>
    [HttpPost("api/squads/{squadId:guid}/invitations")]
    [ProducesResponseType<SquadInvitedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SquadInvitedResponse>> Invite(
        Guid squadId, SquadInvitationRequest request, [FromServices] InviteToSquadHandler handler, CancellationToken cancellationToken)
    {
        var id = await handler.HandleAsync(
            new InviteToSquadCommand(User.GetActorId(), squadId, request.PlayerId, request.PlayerCode), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new SquadInvitedResponse(id, Joined: id is null));
    }

    /// <summary>204: davet geri çekildi.</summary>
    [HttpDelete("api/squads/{squadId:guid}/invitations/{invitationId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> WithdrawInvitation(
        Guid squadId, Guid invitationId, [FromServices] WithdrawSquadInvitationHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new WithdrawSquadInvitationCommand(User.GetActorId(), squadId, invitationId), cancellationToken);
        return NoContent();
    }

    /// <summary>204: takım adı bildirildi. Takıma söylenmez. 409 açık bildirimim var; 429 günde 10.</summary>
    [HttpPost("api/squads/{squadId:guid}/reports")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Report(
        Guid squadId, SquadReportRequest request, [FromServices] ReportSquadHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ReportSquadCommand(User.GetActorId(), squadId, request.Note), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// 200: bağlantının takımı; adı, kaptanı ("Ad S."), kaç kişi. Girişsiz. 404 <c>squad.link_invalid</c> (engel de aynı); 429 IP başına
    /// dakikada 20.
    /// </summary>
    [HttpGet("api/squad-links/{token}")]
    [AllowAnonymous]
    [EnableRateLimiting(FriendLinkRateLimiting.PolicyName)]
    [ProducesResponseType<SquadLinkPreviewResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<SquadLinkPreviewResult>> PreviewLink(
        string token, [FromServices] PreviewSquadLinkHandler handler, CancellationToken cancellationToken)
    {
        Guid? viewer = User.Identity?.IsAuthenticated == true ? User.GetActorId() : null;
        return Ok(await handler.HandleAsync(new PreviewSquadLinkQuery(token, viewer), cancellationToken));
    }

    /// <summary>
    /// 200 <c>{ squadId, name, alreadyMember }</c>: takıma girdim, onay beklemeden. 403 <c>profile.required</c>; 404
    /// <c>squad.link_invalid</c>; 409 <c>squad.removed_before</c>, <c>squad.full</c>, <c>squad.too_many_memberships</c>; 429.
    /// </summary>
    [HttpPost("api/squad-links/{token}/accept")]
    [EnableRateLimiting(FriendLinkRateLimiting.PolicyName)]
    [ProducesResponseType<JoinSquadResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<JoinSquadResult>> AcceptLink(
        string token, [FromServices] JoinSquadByLinkHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(new JoinSquadByLinkCommand(User.GetActorId(), token), cancellationToken));

    /// <summary>200: adı bildirilmiş takımlar, en eskisi üstte. Yalnızca site yöneticisi.</summary>
    [HttpGet("api/admin/squad-reports")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<IReadOnlyList<ReportedSquadResult>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<ReportedSquadResult>>> Reported(
        [FromServices] ListReportedSquadsHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(cancellationToken));

    /// <summary>204: <c>{ action }</c> Dismiss | ResetName | Close; açık bildirimler kapanır, işlem kaydına yazılır. 409 açık bildirim yok. Yalnızca site yöneticisi.</summary>
    [HttpPost("api/admin/squads/{squadId:guid}/moderation")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Moderate(
        Guid squadId, ModerateSquadRequest request, [FromServices] ModerateSquadHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ModerateSquadCommand(User.GetActorId(), squadId, request.Action), cancellationToken);
        return NoContent();
    }
}
