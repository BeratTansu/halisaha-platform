using System.Text;
using Halisaha.Web.Session;

namespace Halisaha.Web.Tests.Session;

/// <summary>Dilim 26 Parti 2: token'dan rol (yalnızca yönlendirme için; koruma API'de).</summary>
public class TokenRolesTests
{
    private static string Token(string payloadJson) =>
        "eyJhbGciOiJIUzI1NiJ9." + Convert.ToBase64String(Encoding.UTF8.GetBytes(payloadJson)).TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".sig";

    [Theory]
    [InlineData("""{"sub":"a","role":["Admin"]}""", true)]
    [InlineData("""{"sub":"a","role":"Admin"}""", true)]
    [InlineData("""{"sub":"a","role":["Player","Admin"]}""", true)]
    [InlineData("""{"sub":"a"}""", false)]
    [InlineData("""{"sub":"a","role":["admin"]}""", false)]
    [InlineData("""{"sub":"a","role":42}""", false)]
    public void ReadsTheRoleClaim(string payload, bool admin) => Assert.Equal(admin, TokenRoles.Contains(Token(payload), "Admin"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("current-token")]
    [InlineData("a.!!!.c")]
    [InlineData("a.bm90LWpzb24.c")] // "not-json"
    public void ABrokenToken_MeansNoRole(string? token) => Assert.False(TokenRoles.Contains(token, "Admin"));

    [Fact]
    public void TheStore_ForgetsTheRole_OnSignOut()
    {
        var store = new AccessTokenStore();
        store.Set(new AuthResponse(Guid.NewGuid(), Token("""{"role":["Admin"]}"""), 900));
        Assert.True(store.IsAdmin);

        store.Clear();

        Assert.False(store.IsAdmin);
    }
}
