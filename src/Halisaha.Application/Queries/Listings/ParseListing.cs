using System.Globalization;
using FluentValidation;
using Halisaha.Application.Abstractions.Listings;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Rules;
using Microsoft.Extensions.Logging;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Queries.Listings;

/// <summary>
/// İlanı çöz (Dilim 19): organizatörün yapıştırdığı metin → Maç aç formunun önerilen değerleri. HİÇBİR ŞEY YAZMAZ ("hesaplayan
/// kapı yazmaz"); maç yine <c>POST /api/matches</c> ile, onun bütün kurallarıyla açılır (karar 19-7).
/// </summary>
public sealed record ParseListingQuery(Guid ActorId, string? Text)
{
    // Serbest metin, kişisel veri içerebilir: ToString'de görünmez (CreateMatchCommand'daki açıklama gibi).
    public override string ToString() => $"ParseListingQuery {{ ActorId = {ActorId}, Text = *** }}";
}

public sealed class ParseListingQueryValidator : AbstractValidator<ParseListingQuery>
{
    public ParseListingQueryValidator()
    {
        // Açıklamayla aynı sınır (karar 19-3): çağrı başına en kötü maliyet sabit, ilan formdaki açıklamaya sığar.
        RuleFor(q => q.Text).Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("text is required.")
            .Must(t => t is null || t.Trim().Length <= MatchRules.MaxDescriptionLength)
            .WithMessage($"text must be at most {MatchRules.MaxDescriptionLength} characters.");
    }
}

/// <summary>
/// Formun önerisi. Bulunamayan ya da kurallara uymayan alan <c>null</c>: organizatör seçer ("SEÇ"). Her bulunan alan ilandan
/// kanıtını taşır (karar 19-6); güven yüzdesi yok.
/// </summary>
public sealed record ListingParseResult(
    ListingVenue? Venue,
    ListingField<DateOnly>? Date,
    ListingField<TimeOnly>? Time,
    ListingField<MatchType>? Type,
    ListingField<int>? TeamSize,
    ListingGuests? Guests)
{
    /// <summary>
    /// Açıklama alanına önerilen metin: ilanın kendisi, telefon ve e-postası çıkarılmış (kaleci, ücret gibi formda yeri
    /// olmayan bilgiler kaybolmasın). Açıklamayı maçı gören herkes okur; numara orada görünmemeli.
    /// </summary>
    public string Description { get; init; } = "";

    /// <summary>
    /// İlanda bir saha adı var ama kayıtlı aktif sahalarda bulunamadı (ya da birden çoğu eşit uydu): organizatöre neden "Seç"
    /// dendiği söylenir. Saha bulunduysa ya da ilanda saha yoksa <c>null</c>.
    /// </summary>
    public string? UnmatchedVenue { get; init; }
}

public sealed record ListingField<T>(T Value, string Evidence)
    where T : struct;

public sealed record ListingVenue(int Id, string Name, int DistrictId, int ProvinceId, string Evidence);

/// <summary>
/// Organizatörün dışında gelecek kişi sayısı (karar 19-5). <see cref="Missing"/> doluysa sayı ilandaki "X kişi eksik"ten
/// hesaplandı: kapasite − sen − eksik. İstemci bunu açıkça yazar ("«3 kişi eksik» → sen + 10").
/// </summary>
public sealed record ListingGuests(int Count, string Evidence, int? Missing);

public sealed class ParseListingHandler(
    IValidator<ParseListingQuery> validator,
    IUserQueries users,
    IVenueQueries venues,
    IListingParser parser,
    IListingParseBudget budget,
    TimeProvider timeProvider,
    ILogger<ParseListingHandler> logger)
{
    public async Task<ListingParseResult> HandleAsync(ParseListingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        // Karar 8 sırası: Şekil (400) → Kim (403) → Ne. Maç açamayan (admin) ilan da çözdüremez: kotayı harcamasın.
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        if (!await users.HasPlayerProfileAsync(query.ActorId, cancellationToken))
        {
            throw MatchCreationErrors.PlayerProfileRequired();
        }

        if (!budget.TryConsume())
        {
            logger.LogWarning("Listing parse refused: the daily limit is used up.");
            throw ListingErrors.Unavailable();
        }

        var activeVenues = await venues.ListActiveAsync(null, cancellationToken);
        ListingParseResult result;
        try
        {
            result = await ListingPipeline.RunAsync(parser, query.Text!, timeProvider.GetUtcNow(), activeVenues, cancellationToken);
        }
        catch (ListingParserUnavailableException exception)
        {
            // Ayrıntı log'da (metin değil, sebep); istemciye tek kod.
            logger.LogWarning(exception, "Listing parse failed: the language model is unavailable.");
            throw ListingErrors.Unavailable();
        }

        logger.LogInformation(
            "Listing parsed: venue {Venue}, date {Date}, time {Time}, type {Type}, size {Size}, guests {Guests}.",
            result.Venue is not null, result.Date is not null, result.Time is not null, result.Type is not null,
            result.TeamSize is not null, result.Guests is not null);
        return result;
    }

    /// <summary>Modelin ham cevabını kurallarla okur. Model ne derse desin buradan geçmeyen değer forma gitmez.</summary>
    internal static ListingParseResult Resolve(
        ListingExtraction extraction, string maskedText, DateTimeOffset nowLocal, IReadOnlyList<VenueResult> activeVenues)
    {
        var text = ListingText.Fold(maskedText);
        var today = DateOnly.FromDateTime(nowLocal.DateTime);

        var date = Read(extraction.Date, text, ParseDate);
        if (date is not null && (date.Value < today || date.Value > today.AddDays((int)MatchRules.MaxScheduleAhead.TotalDays)))
        {
            date = null; // geçmiş ya da 30 günden ileri: forma koymak hatayı yalnızca erteler
        }

        var time = Read(extraction.Time, text, ParseTime);
        if (time is not null && date is not null && date.Value == today && time.Value <= TimeOnly.FromDateTime(nowLocal.DateTime))
        {
            time = null; // bugün ve saat geçmiş
        }

        var type = Read(extraction.Type, text, ParseType);
        var size = Read(extraction.TeamSize, text, ParseInt);
        if (size is not null && size.Value is < MatchRules.MinTeamSize or > MatchRules.MaxTeamSize)
        {
            size = null;
        }

        var venue = ReadVenue(extraction.Venue, text, activeVenues);
        return new ListingParseResult(
            venue,
            date,
            time,
            type,
            size,
            ReadGuests(extraction, text, type?.Value, size?.Value))
        {
            UnmatchedVenue = venue is null && Evidence(extraction.Venue, text) is not null && !string.IsNullOrWhiteSpace(extraction.Venue!.Value)
                ? Shorten(extraction.Venue.Value.Trim())
                : null,
        };
    }

    private static string Shorten(string text) => text.Length <= 60 ? text : text[..59] + "…";

    private static ListingVenue? ReadVenue(ExtractedValue? value, string text, IReadOnlyList<VenueResult> activeVenues)
    {
        if (Evidence(value, text) is not { } evidence || string.IsNullOrWhiteSpace(value!.Value))
        {
            return null;
        }

        return VenueMatcher.Match(value.Value, activeVenues) is { } venue
            ? new ListingVenue(venue.Id, venue.Name, venue.District.Id, venue.Province.Id, evidence)
            : null;
    }

    /// <summary>
    /// Karar 19-5. Açık sayı ("ben + 2 arkadaşım") ya da "X kişi eksik"ten hesap (kapasite − 1 − X). İkisi birden gelip
    /// çelişirse, hesap tür ve kaça kaç olmadan yapılamıyorsa ya da sonuç aralık dışıysa alan boş kalır: tahmin yok.
    /// </summary>
    private static ListingGuests? ReadGuests(ListingExtraction extraction, string text, MatchType? type, int? teamSize)
    {
        var explicitCount = Read(extraction.GuestCount, text, ParseInt);
        var missing = Read(extraction.MissingCount, text, ParseInt);
        int? capacity = type is { } t && teamSize is { } s ? MatchSizes.CapacityOf(t, s) : null;

        ListingGuests? fromMissing = null;
        if (missing is not null)
        {
            if (capacity is not { } cap || missing.Value < 0 || missing.Value > cap - 1)
            {
                return null; // hesap yapılamıyor ya da tutmuyor
            }

            fromMissing = new ListingGuests(cap - 1 - missing.Value, missing.Evidence, missing.Value);
        }

        if (explicitCount is not null)
        {
            var max = (capacity ?? MatchRules.MaxCapacity) - 1;
            if (explicitCount.Value < 0 || explicitCount.Value > max)
            {
                return null;
            }

            if (fromMissing is not null && fromMissing.Count != explicitCount.Value)
            {
                return null; // iki sayı çelişiyor: organizatör seçsin
            }

            return new ListingGuests(explicitCount.Value, explicitCount.Evidence, fromMissing?.Missing);
        }

        return fromMissing;
    }

    private static ListingField<T>? Read<T>(ExtractedValue? value, string text, Func<string, T?> parse)
        where T : struct =>
        Evidence(value, text) is { } evidence && value!.Value is { } raw && parse(raw.Trim()) is { } parsed
            ? new ListingField<T>(parsed, evidence)
            : null;

    /// <summary>
    /// Kanıt kapısı (karar 19-6): modelin alıntısı ilanda (katlanmış hâliyle) birebir geçmiyorsa değer uydurma sayılır ve atılır.
    /// Dönen kanıt kısaltılmış (en fazla 60 karakter) ve maskelenmiş metinden: istemci onu "ilanda: «…»" diye gösterir.
    /// </summary>
    private static string? Evidence(ExtractedValue? value, string foldedText)
    {
        if (value?.Evidence is not { } evidence || string.IsNullOrWhiteSpace(evidence))
        {
            return null;
        }

        var folded = ListingText.Fold(evidence);
        if (folded.Length == 0 || !foldedText.Contains(folded, StringComparison.Ordinal))
        {
            return null;
        }

        var trimmed = evidence.Trim();
        return trimmed.Length <= 60 ? trimmed : trimmed[..59] + "…";
    }

    private static DateOnly? ParseDate(string value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>Formdaki saatler yarım saatlik (halısaha böyle kiralanır); 20:15 forma konamaz.</summary>
    private static TimeOnly? ParseTime(string value) =>
        TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) && time.Minute % 30 == 0
            ? time
            : null;

    private static MatchType? ParseType(string value) => value.ToLowerInvariant() switch
    {
        "mixed" => MatchType.Mixed,
        "opponent" => MatchType.WithOpponent,
        _ => null,
    };

    private static int? ParseInt(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
}
