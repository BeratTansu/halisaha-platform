using Halisaha.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// Yalnızca test projesinde: hata türünün HTTP eşlemesini, o türü kullanan gerçek endpoint'ten bağımsız kanıtlar.
/// <see cref="AddTo"/> ile eklenen host'larda vardır.
/// </summary>
[ApiController]
[Route(BasePath)]
[AllowAnonymous]
public sealed class ErrorTestController : ControllerBase
{
    public const string BasePath = "__test/errors";

    public static void AddTo(IWebHostBuilder builder) =>
        builder.ConfigureServices(services => services.AddControllers().AddApplicationPart(typeof(ErrorTestController).Assembly));

    [HttpGet("not-found")]
    public IActionResult NotFoundError() => throw DomainException.NotFound("test.not_found", "The thing does not exist.");
}
