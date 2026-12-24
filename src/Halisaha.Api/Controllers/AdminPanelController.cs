using Halisaha.Api.Contracts.Admin;
using Halisaha.Application.Authorization;
using Halisaha.Application.Queries.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Yönetici panelinin okuma uçları (Dilim 36a): Özet ve Sahalar. Hepsi yalnızca Admin rolü (diğerlerine 403). Sahayı yazan uçlar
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
}
