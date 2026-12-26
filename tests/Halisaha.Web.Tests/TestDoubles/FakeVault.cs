using Halisaha.Web.Session;

namespace Halisaha.Web.Tests.TestDoubles;

/// <summary>Telefonun şifreli deposunun yerine.</summary>
public sealed class FakeVault : IRefreshTokenVault
{
    public string? Token { get; set; }

    public Task<string?> ReadAsync() => Task.FromResult(Token);

    public Task WriteAsync(string refreshToken)
    {
        Token = refreshToken;
        return Task.CompletedTask;
    }

    public Task ClearAsync()
    {
        Token = null;
        return Task.CompletedTask;
    }
}
