using System.Text;
using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Queries.Matches;

/// <summary>Arama sınırları tek yerde (Dilim 7 planı).</summary>
public static class MatchSearchLimits
{
    public const double DefaultRadiusKm = 10;
    public const double MaxRadiusKm = 50;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;

    /// <summary>
    /// Sayfa üst sınırı: (sayfa - 1) * sayfa boyutu taşmasın, derin OFFSET veritabanını yormasın. 50 km'de
    /// 100 sayfa × 50 maç = 5000 maçtan sonrasına kimse bakmaz.
    /// </summary>
    public const int MaxPage = 100;
}

/// <summary>Nerede aranacağı: ya bir nokta + yarıçap ya da bir ilçe. İkisi aynı anda olamaz (tip bunu garanti eder).</summary>
public abstract record SearchArea;

/// <summary>Kullanıcının konumu. Saklanmaz, loglanmaz: ToString koordinatları göstermez.</summary>
public sealed record NearPoint(double Latitude, double Longitude, double RadiusKm) : SearchArea
{
    protected override bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Latitude = ***, Longitude = ***, RadiusKm = {RadiusKm}");
        return true;
    }
}

public sealed record InDistrict(int DistrictId) : SearchArea;

/// <param name="Now">"Başlamamış" bu ana göre; handler TimeProvider'dan verir, SQL'in kendi saati kullanılmaz.</param>
/// <param name="Take">Bir sayfa + 1: fazladan gelen satır "sonraki sayfa var" demek (ayrı COUNT sorgusu yok).</param>
/// <param name="ViewerId">Arayan: her satırda onun o maçla ilgili gerçekleri gelir (Dilim 13, rozet).</param>
public sealed record MatchSearchCriteria(SearchArea Area, DateTimeOffset Now, int Skip, int Take, Guid ViewerId);

/// <summary>Bir arama satırı, saklanan hâliyle. Eksik oyuncu handler'da domain formülüyle hesaplanır.</summary>
/// <param name="DistanceKm">Yalnızca konumla aramada; ilçe aramasında <c>null</c>.</param>
public sealed record MatchSearchRow(
    Guid Id,
    MatchType Type,
    DateTimeOffset StartsAt,
    int Capacity,
    int ExternalPlayerCount,
    int RosterCount,
    int VenueId,
    string VenueName,
    string DistrictName,
    double? DistanceKm,
    MatchViewerRow Viewer)
{
    public int? PricePerPlayer { get; init; }
}

/// <param name="MyStatus">
/// Arayanın bu maçla ilişkisi (Dilim 13, karar 2B): Organizer, Participant, Invited, Applicant; ilişki yoksa ya da
/// reddedildiyse <c>null</c> (rozet yok).
/// </param>
public sealed record MatchSummaryResult(
    Guid Id,
    MatchType Type,
    DateTimeOffset StartsAt,
    int Capacity,
    int MissingPlayers,
    int VenueId,
    string VenueName,
    string DistrictName,
    double? DistanceKm,
    ViewerRelation? MyStatus)
{
    /// <summary>Dilim 26 (A5, V5 A): bu maçın kadrosundaki arkadaşların; yoksa <c>null</c>.</summary>
    public FriendsInMatchResult? Friends { get; init; }

    /// <summary>Dilim 34: kişi başı ücret, TL; yazılmadıysa <c>null</c>.</summary>
    public int? PricePerPlayer { get; init; }
}

/// <summary>
/// "Mert bu maçta" / "Mert ve 2 arkadaşın bu maçta": ilk arkadaşın "Ad S." adı (ada göre ilk) ve kaç arkadaşın kadroda. Kadro zaten
/// herkese açık (maç sayfası); yeni bir bilgi açılmaz.
/// </summary>
public sealed record FriendsInMatchResult(string FirstName, int Count);

public sealed record MatchSearchResult(IReadOnlyList<MatchSummaryResult> Items, int Page, int PageSize, bool HasMore);

/// <summary>
/// Maç arama. <see cref="ActorId"/> yalnızca bölge verilmediğinde profil ilçesini bulmak için (token'dan gelir).
/// Değerler nullable: verilmeyen alan varsayılana düşer, 0'a değil.
/// </summary>
public sealed record SearchMatchesQuery(
    Guid ActorId,
    double? Latitude,
    double? Longitude,
    double? RadiusKm,
    int? DistrictId,
    int? Page,
    int? PageSize)
{
    // Konum kişisel veri (envanter: "arama konumu saklanmaz, loglanmaz"). ToString'de görünmez.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, Latitude = ***, Longitude = ***, RadiusKm = {RadiusKm}, ");
        builder.Append($"DistrictId = {DistrictId}, Page = {Page}, PageSize = {PageSize}");
        return true;
    }
}

public sealed class SearchMatchesQueryValidator : AbstractValidator<SearchMatchesQuery>
{
    public SearchMatchesQueryValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        // Konum ya tam (enlem + boylam) ya hiç: yarım konumla aramak sessizce ilçeye düşmesin.
        RuleFor(q => q.Latitude).NotNull().When(q => q.Longitude is not null).InclusiveBetween(-90, 90);
        RuleFor(q => q.Longitude).NotNull().When(q => q.Latitude is not null).InclusiveBetween(-180, 180);

        RuleFor(q => q.RadiusKm)
            .Null().When(q => q.Latitude is null, ApplyConditionTo.CurrentValidator)
            .WithMessage("A radius needs a location.")
            .GreaterThan(0)
            .LessThanOrEqualTo(MatchSearchLimits.MaxRadiusKm);

        // İkisi birden gelirse hangisinin kazandığını tahmin ettirmeyiz: 400.
        RuleFor(q => q.DistrictId)
            .Null().When(q => q.Latitude is not null, ApplyConditionTo.CurrentValidator)
            .WithMessage("Search near a location or in a district, not both.")
            .GreaterThan(0);

        RuleFor(q => q.Page).InclusiveBetween(1, MatchSearchLimits.MaxPage);
        RuleFor(q => q.PageSize).InclusiveBetween(1, MatchSearchLimits.MaxPageSize);
    }
}

public sealed class SearchMatchesHandler(
    IValidator<SearchMatchesQuery> validator,
    IUserQueries users,
    IMatchQueries matches,
    IFriendQueries friends,
    TimeProvider timeProvider)
{
    public async Task<MatchSearchResult> HandleAsync(SearchMatchesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        // Şekil
        await validator.ValidateAndThrowAsync(query, cancellationToken);

        // Bölge: konum > ilçe > profil ilçesi
        var area = await ResolveAreaAsync(query, cancellationToken);

        var page = query.Page ?? 1;
        var pageSize = query.PageSize ?? MatchSearchLimits.DefaultPageSize;
        var criteria = new MatchSearchCriteria(
            area, timeProvider.GetUtcNow(), Skip: (page - 1) * pageSize, Take: pageSize + 1, ViewerId: query.ActorId);

        var rows = await matches.SearchAsync(criteria, cancellationToken);

        var items = rows.Take(pageSize).Select(row => new MatchSummaryResult(
            row.Id,
            row.Type,
            row.StartsAt,
            row.Capacity,
            Match.CountMissing(row.Capacity, row.ExternalPlayerCount, row.RosterCount),
            row.VenueId,
            row.VenueName,
            row.DistrictName,
            // 100 m hassasiyet yeter; virgülden sonraki 12 basamak bir şey anlatmaz.
            row.DistanceKm is { } km ? Math.Round(km, 1) : null,
            MyStatus(row.Viewer))
        {
            PricePerPlayer = row.PricePerPlayer,
        }).ToList();

        if (items.Count > 0)
        {
            var inMatch = await friends.FriendsInMatchesAsync(query.ActorId, [.. items.Select(i => i.Id)], cancellationToken);
            items = [.. items.Select(i => i with { Friends = inMatch.GetValueOrDefault(i.Id) })];
        }

        return new MatchSearchResult(items, page, pageSize, HasMore: rows.Count > pageSize);
    }

    /// <summary>Sıralama kuralı domain'de tek yerde; burada yalnızca rozetsiz ilişkiler <c>null</c>'a çevrilir.</summary>
    private static ViewerRelation? MyStatus(MatchViewerRow viewer) => ViewerActions.RelationOf(viewer.ToFacts()) switch
    {
        ViewerRelation.None or ViewerRelation.Rejected => null,
        var relation => relation,
    };

    private async Task<SearchArea> ResolveAreaAsync(SearchMatchesQuery query, CancellationToken cancellationToken)
    {
        if (query is { Latitude: { } latitude, Longitude: { } longitude })
        {
            return new NearPoint(latitude, longitude, query.RadiusKm ?? MatchSearchLimits.DefaultRadiusKm);
        }

        if (query.DistrictId is { } districtId)
        {
            return new InDistrict(districtId);
        }

        var preferredDistrictId = await users.GetPreferredDistrictIdAsync(query.ActorId, cancellationToken);

        return preferredDistrictId is { } profileDistrictId
            ? new InDistrict(profileDistrictId)
            : throw DomainException.Validation(
                "match.search_area_required", "Give a location or a district; there is no profile district to fall back to.");
    }
}
