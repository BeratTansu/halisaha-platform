using Halisaha.Application.Queries.Locations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// İl ve ilçe seçim listeleri (Dilim 12, kayıt ekranı). Anonim: kayıt girişten önce yapılır. Seed verisi, kişisel veri
/// yok; liste Türkçe alfabeyle sıralı. Veri yalnızca deploy'da değişir: tarayıcı bir gün önbellekte tutabilir.
/// </summary>
[ApiController]
[Route("api/locations")]
[AllowAnonymous]
public sealed class LocationsController : ControllerBase
{
    private const string OneDay = "public, max-age=86400";

    /// <summary>Bütün iller: <c>[{ id, name }]</c>.</summary>
    [HttpGet("provinces")]
    [ProducesResponseType<IReadOnlyList<LocationOption>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LocationOption>>> ListProvinces(
        [FromServices] ListProvincesHandler handler, CancellationToken cancellationToken)
    {
        var provinces = await handler.HandleAsync(cancellationToken);
        Response.Headers.CacheControl = OneDay;
        return Ok(provinces);
    }

    /// <summary>İlin ilçeleri: <c>[{ id, name }]</c>. 404 <c>location.province_not_found</c>.</summary>
    [HttpGet("provinces/{provinceId:int}/districts")]
    [ProducesResponseType<IReadOnlyList<LocationOption>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<LocationOption>>> ListDistricts(
        int provinceId, [FromServices] ListDistrictsHandler handler, CancellationToken cancellationToken)
    {
        var districts = await handler.HandleAsync(new ListDistrictsQuery(provinceId), cancellationToken);
        Response.Headers.CacheControl = OneDay;
        return Ok(districts);
    }
}
