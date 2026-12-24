using Halisaha.Api.Contracts.Admin;
using Halisaha.Application.Authorization;
using Halisaha.Application.Queries.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Yönetici panelinin okuma uçları (Dilim 36a, 36b): Özet, Sahalar, Üyeler, Maçlar, İşlem kaydı. Hepsi yalnızca Admin rolü (diğerlerine 403). Sahayı yazan uçlar
/// <see cref="VenuesController"/>'da kaldı: tek kural, tek yer.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
public sealed class AdminPanelController : ControllerBase
{
    /// <summary>200: ilgilenilecekler, toplamlar, sekiz haftanın gidişi. Kişi bilgisi dönmez.</summary>
    [HttpGet("api/admin/overview")]
    [ProducesResponseType<AdminOverviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AdminOverviewResponse>> Overview(
        [FromServices] GetAdminOverviewHandler handler, CancellationToken cancellationToken) =>
        Ok(AdminOverviewResponse.From(await handler.HandleAsync(new GetAdminOverviewQuery(), cancellationToken)));

    /// <summary>200: açık şikâyet sayısı (menüdeki sayı).</summary>
    [HttpGet("api/admin/reports/open-count")]
    [ProducesResponseType<OpenReportCountResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<OpenReportCountResponse>> OpenReportCount(
        [FromServices] CountOpenReportsHandler handler, CancellationToken cancellationToken) =>
        Ok(new OpenReportCountResponse(await handler.HandleAsync(new CountOpenReportsQuery(), cancellationToken)));

    /// <summary>
    /// 200: sahalar, kapalılar dahil. <c>search</c> ad, adres ve ilçede; <c>status</c> Active | Closed; <c>sort</c> Name | UpcomingMatches;
    /// sayfa 1'den, en çok 100 satır. 400 <c>validation.failed</c>.
    /// </summary>
    [HttpGet("api/admin/venues")]
    [ProducesResponseType<AdminVenueListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AdminVenueListResponse>> Venues(
        [FromQuery] string? search,
        [FromQuery] int? provinceId,
        [FromQuery] int? districtId,
        [FromQuery] AdminVenueStatus? status,
        [FromQuery] AdminVenueSort? sort,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] ListAdminVenuesHandler handler,
        CancellationToken cancellationToken) =>
        Ok(AdminVenueListResponse.From(await handler.HandleAsync(
            new ListAdminVenuesQuery(search, provinceId, districtId, status, sort, page, pageSize), cancellationToken)));

    /// <summary>200: tek saha ve maç sayıları, kapalı olsa da. 404 <c>venue.not_found</c>.</summary>
    [HttpGet("api/admin/venues/{venueId:int}")]
    [ProducesResponseType<AdminVenueResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminVenueResponse>> Venue(
        int venueId, [FromServices] GetAdminVenueHandler handler, CancellationToken cancellationToken) =>
        Ok(AdminVenueResponse.From(await handler.HandleAsync(new GetAdminVenueQuery(venueId), cancellationToken)));

    /// <summary>
    /// 200: üyeler (Dilim 36b); silinen hesap ve yönetici yok. Tam ad; telefon ve e-posta dönmez. <c>search</c> ad ve ilçede; <c>status</c>
    /// Active | Suspended; <c>sort</c> Newest | Name. 400 <c>validation.failed</c>.
    /// </summary>
    [HttpGet("api/admin/members")]
    [ProducesResponseType<AdminMemberListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminMemberListResponse>> Members(
        [FromQuery] string? search,
        [FromQuery] AdminMemberStatus? status,
        [FromQuery] AdminMemberSort? sort,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] ListAdminMembersHandler handler,
        CancellationToken cancellationToken) =>
        Ok(AdminMemberListResponse.From(await handler.HandleAsync(new ListAdminMembersQuery(search, status, sort, page, pageSize), cancellationToken)));

    /// <summary>200: tek üye, hakkındaki şikâyetler ve askı geçmişi. 404 <c>player.not_found</c>.</summary>
    [HttpGet("api/admin/members/{userId:guid}")]
    [ProducesResponseType<AdminMemberDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminMemberDetailResponse>> Member(
        Guid userId,
        [FromServices] GetAdminMemberHandler handler,
        CancellationToken cancellationToken) =>
        Ok(AdminMemberDetailResponse.From(await handler.HandleAsync(new GetAdminMemberQuery(userId), cancellationToken)));

    /// <summary>
    /// 200: maçlar, salt okunur. <c>when</c> Upcoming (varsayılan) | Past | Cancelled; <c>search</c> saha, ilçe ve organizatörde;
    /// <c>venueId</c>, <c>memberId</c> (açtığı ya da kadrosunda olduğu). 400 <c>validation.failed</c>.
    /// </summary>
    [HttpGet("api/admin/matches")]
    [ProducesResponseType<AdminMatchListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminMatchListResponse>> Matches(
        [FromQuery] string? search,
        [FromQuery] AdminMatchWhen? when,
        [FromQuery] int? venueId,
        [FromQuery] Guid? memberId,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] ListAdminMatchesHandler handler,
        CancellationToken cancellationToken) =>
        Ok(AdminMatchListResponse.From(await handler.HandleAsync(new ListAdminMatchesQuery(search, when, venueId, memberId, page, pageSize), cancellationToken)));

    /// <summary>200: tek maç ve kadrosu; telefon ve sohbet yok. 404 <c>match.not_found</c>.</summary>
    [HttpGet("api/admin/matches/{matchId:guid}")]
    [ProducesResponseType<AdminMatchDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminMatchDetailResponse>> Match(
        Guid matchId,
        [FromServices] GetAdminMatchHandler handler,
        CancellationToken cancellationToken) =>
        Ok(AdminMatchDetailResponse.From(await handler.HandleAsync(new GetAdminMatchQuery(matchId), cancellationToken)));

    /// <summary>200: işlem kaydı, en yeni üstte. <c>group</c> Venues | Members. 400 <c>validation.failed</c>.</summary>
    [HttpGet("api/admin/actions")]
    [ProducesResponseType<AdminActionListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminActionListResponse>> Actions(
        [FromQuery] AdminActionGroup? group,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] ListAdminActionsHandler handler,
        CancellationToken cancellationToken) =>
        Ok(AdminActionListResponse.From(await handler.HandleAsync(new ListAdminActionsQuery(group, page, pageSize), cancellationToken)));
}
