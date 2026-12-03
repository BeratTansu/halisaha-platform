namespace Halisaha.Web.Session;

/// <summary>Giriş sayfasının adresi: dönülecek sayfa <c>returnUrl</c> olarak taşınır (karar 3B).</summary>
public static class LoginAddress
{
    public static string For(string? returnUrl, bool expired = false)
    {
        var destination = ReturnUrl.Sanitize(returnUrl);
        var query = new List<string>();
        if (expired)
        {
            query.Add("expired=true");
        }

        if (destination != ReturnUrl.Home)
        {
            query.Add("returnUrl=" + Uri.EscapeDataString(destination));
        }

        return query.Count == 0 ? "/login" : "/login?" + string.Join('&', query);
    }
}
