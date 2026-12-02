using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Halisaha.Api.Tests.Errors;

/// <summary>DomainException türlerinin HTTP eşlemesi, veritabanı olmadan (ApiExceptionHandler).</summary>
public sealed class ErrorMappingTests : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory =
        TestApp.Create(TestApp.UnusedConnectionString, ErrorTestController.AddTo);

    [Fact]
    public async Task NotFound_Returns404Problem_WithItsCode()
    {
        var response = await _factory.CreateClient().GetAsync($"/{ErrorTestController.BasePath}/not-found");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(404, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("test.not_found", json.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty("traceId").GetString()));
    }

    public void Dispose() => _factory.Dispose();
}
