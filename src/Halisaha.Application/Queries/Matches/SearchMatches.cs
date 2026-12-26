using System.Text;
using FluentValidation;
using FluentValidation.Results;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Availability;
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

    /// <summary>Gün çipleri (Dilim 34): bugünden başlayarak kaç gün sayılır.</summary>
    public const int DayChips = 7;

    /// <summary>"Yakın ilçelerden" (Dilim 34): ilçenin listesi bundan kısaysa eklenir; en çok bu kadar maç.</summary>
    public const int FewMatches = 5;
    public const int NearbyMatches = 5;
    public const double NearbyRadiusKm = 25;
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

/// <summary>Dilim 34: ilçenin çevresi, ilçenin kendisi hariç. İl sınırına bakmaz: Tuzla'nın komşusu Gebze.</summary>
public sealed record AroundDistrict(int DistrictId, DistrictCentre Centre, double RadiusKm) : SearchArea;

/// <summary>Dilim 34: ilin öteki ilçeleri. İlçede hiç saha yoksa merkezi de yoktur; uzaklık yerine ile bakılır.</summary>
public sealed record RestOfProvince(int DistrictId) : SearchArea;

public sealed record DistrictCentre(double Latitude, double Longitude);

/// <summary>Aynı anda başlayan maçların sayısı ve toplam boş yeri.</summary>
public sealed record MatchStartCount(DateTimeOffset StartsAt, int Matches, int MissingPlayers);

/// <param name="Now">"Başlamamış" bu ana göre; handler TimeProvider'dan verir, SQL'in kendi saati kullanılmaz.</param>
/// <param name="Take">Bir sayfa + 1: fazladan gelen satır "sonraki sayfa var" demek (ayrı COUNT sorgusu yok).</param>
/// <param name="ViewerId">Arayan: her satırda onun o maçla ilgili gerçekleri gelir (Dilim 13, rozet).</param>
/// <param name="Tempo">Karar 42: bu tempodakiler ve temposu yazılmamışlar; yazılmamışlar en sonda.</param>
/// <param name="From">Dilim 34, seçilen gün: bu andan (dahil) <paramref name="Until"/>'e (hariç) başlayanlar.</param>
public sealed record MatchSearchCriteria(
    SearchArea Area, DateTimeOffset Now, int Skip, int Take, Guid ViewerId, DateTimeOffset? From = null, DateTimeOffset? Until = null,
    Tempo? Tempo = null);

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
    public Tempo? Tempo { get; init; }
    public Squads.SquadBadge? Squad { get; init; }

    /// <summary>Dilim 35: haftalık soruya cevap bekleyen kadro için tutulan yer; aramada boş sayılmaz.</summary>
    public int HeldSpots { get; init; }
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

    /// <summary>Karar 42: maçın havası ve takım maçıysa takımı.</summary>
    public Tempo? Tempo { get; init; }
    public Squads.SquadBadge? Squad { get; init; }
}

/// <summary>
/// "Mert bu maçta" / "Mert ve 2 arkadaşın bu maçta": ilk arkadaşın "Ad S." adı (ada göre ilk) ve kaç arkadaşın kadroda. Kadro zaten
/// herkese açık (maç sayfası); yeni bir bilgi açılmaz.
/// </summary>
public sealed record FriendsInMatchResult(string FirstName, int Count);

public sealed record MatchSearchResult(IReadOnlyList<MatchSummaryResult> Items, int Page, int PageSize, bool HasMore)
{
    /// <summary>
    /// Dilim 34: önümüzdeki yedi günün maç sayıları, yalnızca maçı olan günler; seçili günden bağımsız. İlk sayfada dolu.
    /// </summary>
    public IReadOnlyList<MatchDayCount>? Days { get; init; }

    /// <summary>Dilim 34: ilçede az maç varsa çevredekiler; gerek yoksa ya da çevrede de yoksa <c>null</c>.</summary>
    public NearbyMatchesResult? Nearby { get; init; }
}

/// <param name="Date">Türkiye saatiyle gün.</param>
public sealed record MatchDayCount(DateOnly Date, int Matches, int MissingPlayers);

/// <param name="Scope">Başlığı seçer: gerçekten yakın mı, yoksa yalnızca aynı ilde mi.</param>
public sealed record NearbyMatchesResult(NearbyScope Scope, IReadOnlyList<MatchSummaryResult> Items);

public enum NearbyScope
{
    /// <summary>İlçenin sahalarının ortasından 25 km içinde, yakından uzağa.</summary>
    Near = 1,

    /// <summary>İlçede saha yok: aynı ilin öteki ilçeleri, en erkenden.</summary>
    Province = 2,
}

/// <summary>
/// Maç arama. <see cref="ActorId"/> token'dan gelir: bölge verilmediğinde profil ilçesi, rozetler ve arkadaşlar onundur.
/// <c>null</c> = misafir (giriş yapmamış): bölgeyi kendi verir, kişiye özel hiçbir şey hesaplanmaz.
/// Değerler nullable: verilmeyen alan varsayılana düşer, 0'a değil.
/// </summary>
public sealed record SearchMatchesQuery(
    Guid? ActorId,
    double? Latitude,
    double? Longitude,
    double? RadiusKm,
    int? DistrictId,
    int? Page,
    int? PageSize,
    DateOnly? Day = null,
    Tempo? Tempo = null)
{
    // Konum kişisel veri (envanter: "arama konumu saklanmaz, loglanmaz"). ToString'de görünmez.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, Latitude = ***, Longitude = ***, RadiusKm = {RadiusKm}, ");
        builder.Append($"DistrictId = {DistrictId}, Page = {Page}, PageSize = {PageSize}, Day = {Day:yyyy-MM-dd}, Tempo = {Tempo}");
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
        RuleFor(q => q.Tempo).IsInEnum();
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

        var now = timeProvider.GetUtcNow();
        var today = AvailabilityClock.Today(now);
        if (query.Day is { } day && (day < today || day > today.AddDays(MatchRules.MaxScheduleAhead.Days)))
        {
            throw new ValidationException([new ValidationFailure("day", "Day must be today or within the next 30 days.")]);
        }

        var page = query.Page ?? 1;
        var pageSize = query.PageSize ?? MatchSearchLimits.DefaultPageSize;
        var criteria = new MatchSearchCriteria(
            area,
            now,
            Skip: (page - 1) * pageSize,
            Take: pageSize + 1,
            ViewerId: query.ActorId ?? Guid.Empty,
            From: query.Day is { } first ? StartOf(first) : null,
            Until: query.Day is { } last ? StartOf(last.AddDays(1)) : null,
            Tempo: query.Tempo);

        var rows = await matches.SearchAsync(criteria, cancellationToken);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).Select(Summary).ToList();

        // Çipler ve yakın ilçeler yalnızca ilk sayfada (Dilim 34): "daha fazla" onları yeniden istemez.
        var days = page == 1 ? await DaysAsync(area, now, today, query.Tempo, cancellationToken) : null;
        var nearby = page == 1 && !hasMore && items.Count < MatchSearchLimits.FewMatches && area is InDistrict district
            ? await NearbyAsync(district.DistrictId, criteria, cancellationToken)
            : null;

        var ids = items.Concat(nearby?.Items ?? []).Select(i => i.Id).ToList();
        if (query.ActorId is { } actorId && ids.Count > 0)
        {
            var inMatch = await friends.FriendsInMatchesAsync(actorId, ids, cancellationToken);
            MatchSummaryResult WithFriends(MatchSummaryResult item) => item with { Friends = inMatch.GetValueOrDefault(item.Id) };
            items = [.. items.Select(WithFriends)];
            nearby = nearby is null ? null : nearby with { Items = [.. nearby.Items.Select(WithFriends)] };
        }

        return new MatchSearchResult(items, page, pageSize, hasMore) { Days = days, Nearby = nearby };
    }

    /// <summary>Seçili günden bağımsız: "Yarın 5" yazan çip, bugün seçiliyken de 5 der.</summary>
    private async Task<IReadOnlyList<MatchDayCount>> DaysAsync(
        SearchArea area, DateTimeOffset now, DateOnly today, Tempo? tempo, CancellationToken cancellationToken)
    {
        var starts = await matches.CountStartsAsync(area, now, StartOf(today.AddDays(MatchSearchLimits.DayChips)), tempo, cancellationToken);

        return [.. starts
            .GroupBy(s => AvailabilityClock.Today(s.StartsAt))
            .OrderBy(g => g.Key)
            .Select(g => new MatchDayCount(g.Key, g.Sum(s => s.Matches), g.Sum(s => s.MissingPlayers)))];
    }

    /// <summary>
    /// İlçenin merkezi, aktif sahalarının ortalaması. Sahası olmayan ilçede ile bakılır. Uzaklık karta yazılmaz: kullanıcıya değil,
    /// ilçenin ortasına göre; "3,2 km" yazsa kendisine uzaklık sanılırdı.
    /// </summary>
    private async Task<NearbyMatchesResult?> NearbyAsync(int districtId, MatchSearchCriteria criteria, CancellationToken cancellationToken)
    {
        var centre = await matches.GetDistrictCentreAsync(districtId, cancellationToken);
        SearchArea around = centre is null
            ? new RestOfProvince(districtId)
            : new AroundDistrict(districtId, centre, MatchSearchLimits.NearbyRadiusKm);

        var rows = await matches.SearchAsync(
            criteria with { Area = around, Skip = 0, Take = MatchSearchLimits.NearbyMatches }, cancellationToken);

        return rows.Count == 0
            ? null
            : new NearbyMatchesResult(
                centre is null ? NearbyScope.Province : NearbyScope.Near,
                [.. rows.Select(r => Summary(r) with { DistanceKm = null })]);
    }

    /// <summary>Günün Türkiye'deki başlangıcı, UTC (PostgreSQL'e yalnızca UTC gider).</summary>
    private static DateTimeOffset StartOf(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, AvailabilityClock.Zone.GetUtcOffset(local)).ToUniversalTime();
    }

    private static MatchSummaryResult Summary(MatchSearchRow row) => new(
        row.Id,
        row.Type,
        row.StartsAt,
        row.Capacity,
        Match.CountMissing(row.Capacity, row.ExternalPlayerCount, row.RosterCount) - row.HeldSpots,
        row.VenueId,
        row.VenueName,
        row.DistrictName,
        // 100 m hassasiyet yeter; virgülden sonraki 12 basamak bir şey anlatmaz.
        row.DistanceKm is { } km ? Math.Round(km, 1) : null,
        MyStatus(row.Viewer))
    {
        PricePerPlayer = row.PricePerPlayer,
        Tempo = row.Tempo,
        Squad = row.Squad,
    };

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

        var preferredDistrictId = query.ActorId is { } actorId ? await users.GetPreferredDistrictIdAsync(actorId, cancellationToken) : null;

        return preferredDistrictId is { } profileDistrictId
            ? new InDistrict(profileDistrictId)
            : throw DomainException.Validation(
                "match.search_area_required", "Give a location or a district; there is no profile district to fall back to.");
    }
}
