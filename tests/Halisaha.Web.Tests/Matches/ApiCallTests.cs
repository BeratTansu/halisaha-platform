using System.Net;
using Halisaha.Web.Api;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Matches;

/// <summary>Bütün maç çağrılarının ortak kalıbı: değer, API'nin reddi (kodla) ya da ulaşılamaması.</summary>
public sealed class ApiCallTests
{
    private sealed record Thing(string Name);

    private readonly FakeApi _api = new();

    [Fact]
    public async Task Success_ReadsTheBody()
    {
        _api.On("GET api/thing", HttpStatusCode.OK, """{"name":"Arena"}""");

        var result = await ReadAsync();

        Assert.Equal(("Arena", null, false), (result.Value?.Name, result.Error, result.Unreachable));
    }

    [Fact]
    public async Task ARejection_KeepsTheStatusAndTheCode()
    {
        _api.On("GET api/thing", () => FakeApi.Problem(HttpStatusCode.NotFound, "match.not_found"));

        var result = await ReadAsync();

        Assert.Null(result.Value);
        Assert.Equal((HttpStatusCode.NotFound, "match.not_found"), (result.Error!.Status, result.Error.Code));
    }

    [Fact]
    public async Task NoNetwork_IsUnreachable_NotAnError()
    {
        _api.Offline = true;

        var result = await ReadAsync();

        Assert.Equal((true, null), (result.Unreachable, result.Error));
        Assert.Equal((true, null), (await SendAsync()) is var sent ? (sent.Unreachable, sent.Error) : default);
    }

    [Fact]
    public async Task Send_204_IsSuccess_409IsAFailureWithItsCode()
    {
        _api.On("GET api/thing", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Assert.True((await SendAsync()).Succeeded);

        _api.On("GET api/thing", () => FakeApi.Problem(HttpStatusCode.Conflict, "match.full"));
        Assert.Equal("match.full", (await SendAsync()).Error?.Code);
    }

    private Task<ApiResult<Thing>> ReadAsync()
    {
        var http = _api.Client();
        return ApiCall.ReadAsync<Thing>(ct => http.GetAsync("api/thing", ct), CancellationToken.None);
    }

    private Task<ApiResult> SendAsync()
    {
        var http = _api.Client();
        return ApiCall.SendAsync(ct => http.GetAsync("api/thing", ct), CancellationToken.None);
    }
}
