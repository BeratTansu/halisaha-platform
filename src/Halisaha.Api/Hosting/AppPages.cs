using System.Globalization;
using System.Net;
using Halisaha.Application.Commands.Availability;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Email;
using Microsoft.Extensions.Options;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Hosting;

/// <summary>
/// Uygulamanın sayfa adresleri: hepsi aynı index.html, başında paylaşım kartı. WhatsApp ve benzerleri bağlantıyı açınca betik çalıştırmaz,
/// yalnızca bu etiketleri okur. Maç bağlantısında gün, saat, saha ve eksik sayısı yazar; bunlar girişsiz maç sayfasında da olanlar, kişi
/// bilgisi yok. Belirteç taşıyan bağlantılarda (takım, arkadaş daveti) kart geneldir: belirteç etikete yazılmaz.
/// </summary>
public static partial class AppPages
{
    // tr-TR kültür verisine bağlı olmasın: kısaltmalar Web'deki MatchText ile aynı.
    private static readonly string[] Days = ["Paz", "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt"];
    private static readonly string[] Months = ["Oca", "Şub", "Mar", "Nis", "May", "Haz", "Tem", "Ağu", "Eyl", "Eki", "Kas", "Ara"];
    private static readonly string[] Reading = [HttpMethods.Get, HttpMethods.Head];

    public static void MapAppPages(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapMethods("/matches/{matchId:guid}", Reading, MatchPageAsync).AllowAnonymous().ExcludeFromDescription();
        app.MapFallback("{*path:nonfile}", GeneralPageAsync)
            .WithMetadata(new HttpMethodMetadata(Reading)).AllowAnonymous();
    }

    private static async Task<IResult> MatchPageAsync(
        Guid matchId, HttpContext http, GetPublicMatchHandler handler, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        try
        {
            var found = await handler.HandleAsync(new GetPublicMatchQuery(matchId), cancellationToken);
            return await PageAsync(http, TitleOf(found), DescriptionOf(found.Match));
        }
        catch (DomainException)
        {
            // Böyle bir maç yok: sayfanın kendisi söyler, kart geneldir.
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Kart yüzünden sayfa açılmaz olmasın.
            LogPreviewFailed(loggers.CreateLogger(typeof(AppPages)), exception);
        }

        return await PageAsync(http, title: null, description: null);
    }

    // Ayrı ve HttpContext'ten fazlasını alan bir metot: yalnız HttpContext alsaydı RequestDelegate sayılır, dönen sayfa yazılmadan atılırdı.
    private static Task<IResult> GeneralPageAsync(HttpContext http, CancellationToken cancellationToken) => PageAsync(http, title: null, description: null);

    private static async Task<IResult> PageAsync(HttpContext http, string? title, string? description)
    {
        var file = http.RequestServices.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider.GetFileInfo("index.html");
        if (!file.Exists)
        {
            return Results.NotFound();
        }

        await using var stream = file.CreateReadStream();
        using var reader = new StreamReader(stream);
        var html = await reader.ReadToEndAsync(http.RequestAborted);
        var site = http.RequestServices.GetRequiredService<IOptions<EmailOptions>>().Value.PublicBaseUrl.TrimEnd('/');
        http.Response.Headers.CacheControl = "no-cache";
        return Results.Content(html.Replace("</head>", Tags(html, site, title, description) + "</head>", StringComparison.Ordinal), "text/html; charset=utf-8");
    }

    /// <summary>Ürünün adı ve genel açıklama index.html'den okunur: ikinci bir yerde yazılı durmaz.</summary>
    private static string Tags(string html, string site, string? title, string? description)
    {
        var name = Between(html, "<title>", "</title>");
        var general = Between(html, "<meta name=\"description\" content=\"", "\"");
        return string.Join('\n',
            "",
            Tag("og:type", "website"),
            Tag("og:locale", "tr_TR"),
            Tag("og:site_name", name),
            Tag("og:title", title ?? name),
            Tag("og:description", description ?? general),
            Tag("og:image", site + "/img/share.png"),
            Tag("og:image:width", "1200"),
            Tag("og:image:height", "630"),
            "<meta name=\"twitter:card\" content=\"summary_large_image\" />",
            "");
    }

    private static string Tag(string property, string content) => $"<meta property=\"{property}\" content=\"{WebUtility.HtmlEncode(content)}\" />";

    private static string Between(string html, string start, string end)
    {
        var from = html.IndexOf(start, StringComparison.Ordinal);
        if (from < 0)
        {
            return "";
        }

        from += start.Length;
        var to = html.IndexOf(end, from, StringComparison.Ordinal);
        return to < 0 ? "" : WebUtility.HtmlDecode(html[from..to]);
    }

    /// <summary>Gün adıyla yazılır, "bugün" denmez: kart sohbette günlerce durur.</summary>
    private static string TitleOf(PublicMatchResult found)
    {
        var start = TimeZoneInfo.ConvertTime(found.Match.StartsAt, AvailabilityClock.Zone);
        var when = string.Create(CultureInfo.InvariantCulture, $"{Days[(int)start.DayOfWeek]} {start.Day} {Months[start.Month - 1]} {start:HH\\:mm}");
        return found.State switch
        {
            MatchState.Open => $"{when}, {found.MissingPlayers} kişi lazım",
            MatchState.Full => $"{when}, kadro tamam",
            MatchState.Cancelled => $"{when}, maç iptal",
            _ => $"{when}, halısaha maçı",
        };
    }

    private static string DescriptionOf(PublicMatchRow match)
    {
        var size = MatchSizes.TeamSizeOf(match.Type, match.Capacity);
        return $"{match.VenueName}, {match.DistrictName}. {size} kişilik takımlar{(match.PricePerPlayer is { } price ? $", kişi başı {price} TL" : "")}.";
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The match link preview could not be prepared.")]
    private static partial void LogPreviewFailed(ILogger logger, Exception exception);
}
