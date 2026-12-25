using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>
/// Maç sorguları tek SQL komutu: saha, ilçe ve il JOIN ile, organizatör Identity tablosundan JOIN ile, kadro sayısı
/// alt sorguyla gelir. Entity ve kadro belleğe yüklenmez, change tracker'a girmez.
/// </summary>
internal sealed class MatchQueries(HalisahaDbContext context) : IMatchQueries
{
    public Task<MatchSnapshot?> GetAsync(Guid matchId, Guid viewerId, CancellationToken cancellationToken) =>
        (from match in context.Matches
         join organizer in context.Users on match.OrganizerUserId equals organizer.Id
         where match.Id == matchId
         select new MatchSnapshot(
             match.Id,
             match.Type,
             match.Status,
             match.StartsAt,
             match.Capacity,
             match.Guests.Count(),
             match.Participations.Count(),
             match.Description,
             // G1: "Ahmet Y." SQL'de kurulur; tam soyadı veritabanından hiç çıkmaz, yanlışlıkla bir cevaba da sızamaz.
             organizer.ShortName,
             new VenueResult(
                 match.Venue!.Id,
                 match.Venue.Name,
                 match.Venue.Address,
                 match.Venue.Latitude,
                 match.Venue.Longitude,
                 match.Venue.IsActive,
                 new LocationSummary(match.Venue.District!.Id, match.Venue.District.Name),
                 new LocationSummary(match.Venue.District.Province!.Id, match.Venue.District.Province.Name))
             {
                 Phone = match.Venue.Phone,
                 Cover = match.Venue.Cover,
                 TeamSizes = match.Venue.TeamSizes,
                 HasShower = match.Venue.HasShower,
                 HasParking = match.Venue.HasParking,
             },
             // İsteyenin gerçekleri (Dilim 13): yalnızca kendisininki, aynı SQL komutunda alt sorgularla.
             new MatchViewerRow(
                 match.OrganizerUserId == viewerId,
                 match.Participations.Any(p => p.PlayerId == viewerId),
                 context.MatchRequests
                     .Where(r => r.MatchId == match.Id && r.PlayerId == viewerId && r.Status == RequestStatus.Pending)
                     .Select(r => (Guid?)r.Id).FirstOrDefault(),
                 context.MatchRequests
                     .Where(r => r.MatchId == match.Id && r.PlayerId == viewerId && r.Status == RequestStatus.Pending)
                     .Select(r => (RequestType?)r.Type).FirstOrDefault(),
                 context.MatchRequests.Any(r => r.MatchId == match.Id && r.PlayerId == viewerId
                     && r.Type == RequestType.Application && r.Status == RequestStatus.Rejected),
                 match.Participations.Any(p => p.PlayerId == viewerId && p.Attendance == Attendance.Present),
                 context.MatchRequests.Any(r => r.MatchId == match.Id && r.PlayerId == viewerId && r.Status == RequestStatus.Removed),
                 match.IsListed),
             context.ActivePlayerProfiles.Any(p => p.UserId == viewerId),
             match.CompletedAt)
         {
             // Dilim 22: açıklanmış MVP'ler; üyenin adı kullanıcı tablosundan (silinmişse anonim), +1'inki maçtan.
             MvpRevealedAt = match.MvpRevealedAt,
             PricePerPlayer = match.PricePerPlayer,
             Tempo = match.Tempo,
             Squad = context.Squads.Where(s => s.Id == match.SquadId)
                 .Select(s => new MatchSquadRow(
                     s.Id, s.Name, s.Color, match.RosterAnnouncedAt != null, match.IsListed,
                     s.Members.Where(m => m.UserId == viewerId && s.ClosedAt == null).Select(m => (SquadRole?)m.Role).FirstOrDefault(),
                     context.SquadAnswers.Where(a => a.MatchId == match.Id && a.PlayerId == viewerId).Select(a => (bool?)a.IsComing).FirstOrDefault(),
                     // Kadrodaki üye (organizatör dahil) cevap vermese de "geliyor" sayılır.
                     s.Members.Count(m => match.Participations.Any(p => p.PlayerId == m.UserId)
                         || context.SquadAnswers.Any(a => a.MatchId == match.Id && a.PlayerId == m.UserId && a.IsComing)),
                     s.Members.Count(m => !match.Participations.Any(p => p.PlayerId == m.UserId)
                         && !context.SquadAnswers.Any(a => a.MatchId == match.Id && a.PlayerId == m.UserId)))
                 {
                     OpponentMatchId = context.Matches.Where(o => match.PairingId != null && o.PairingId == match.PairingId && o.Id != match.Id)
                         .Select(o => (Guid?)o.Id).FirstOrDefault(),
                     SeeksOpponent = match.SeeksOpponentSince != null,
                 })
                 .FirstOrDefault(),
             RepeatsWeekly = match.RepeatsWeekly,
             NextWeekOpened = match.NextOpenedAt != null,
             UnansweredCalls = context.MatchRequests.Count(r => r.MatchId == match.Id
                 && r.Source == RequestSource.Weekly && r.Status == RequestStatus.Pending),
             ViewerIsCalled = context.MatchRequests.Any(r => r.MatchId == match.Id && r.PlayerId == viewerId
                 && r.Source == RequestSource.Weekly && r.Status == RequestStatus.Pending),
             // Karar 42-7: bağlı maçta tek sonuç; kazananın satırı kendi takımının maçında durur.
             MvpWinners = context.Matches.Where(o => o.Id == match.Id || (match.PairingId != null && o.PairingId == match.PairingId))
                 .SelectMany(o => o.Mvps)
                 .Select(x => new MvpWinnerResult(
                     x.PlayerId != null
                         ? context.Users.Where(u => u.Id == x.PlayerId).Select(u => u.ShortName).FirstOrDefault()
                         : context.MatchGuests.Where(g => g.Id == x.GuestId).Select(g => g.DisplayName).FirstOrDefault(),
                     x.GuestId != null))
                 .ToList(),
         })
        .SingleOrDefaultAsync(cancellationToken);

    public Task<PublicMatchRow?> GetPublicAsync(Guid matchId, CancellationToken cancellationToken) =>
        context.Matches
            .Where(m => m.Id == matchId)
            .Select(m => new PublicMatchRow(
                m.Type, m.Status, m.StartsAt, m.Capacity, m.Guests.Count(), m.Participations.Count(), m.PricePerPlayer,
                m.Venue!.Name, m.Venue.Address, m.Venue.Latitude, m.Venue.Longitude, m.Venue.District!.Name, m.Venue.District.Province!.Name,
                m.Venue.Cover, m.Venue.TeamSizes, m.Venue.HasShower, m.Venue.HasParking))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<MatchRosterResult?> GetRosterAsync(Guid matchId, Guid viewerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // G2 (RosterPhones): pencere "açık ve now < StartsAt + 3 saat". C# fonksiyonu SQL'e çevrilemez; aynı eşitsizlik
        // StartsAt > now - 3 saat olarak burada. Sınır testleri (RosterPhoneEndpointTests) ikisini bağlar.
        var phoneCutoff = now - RosterPhones.VisibleAfterStart;

        return context.Matches
            .Where(m => m.Id == matchId)
            .Select(m => new MatchRosterResult(
                (from participation in m.Participations
                 join player in context.Users on participation.PlayerId equals player.Id
                 join profile in context.PlayerProfiles on participation.PlayerId equals profile.UserId
                 orderby participation.PlayerId == m.OrganizerUserId descending, participation.JoinedAt, participation.PlayerId
                 select new RosterPlayerResult(
                     // G1: herkes herkesi "Ad S." görür, kadrodakiler birbirini de. Soyadın ilk harfi SQL'de kesilir.
                     player.ShortName,
                     profile.PreferredPosition,
                     participation.PlayerId == m.OrganizerUserId,
                     participation.PlayerId == viewerId,
                     // Üç koşul da SQL'de: koşulu tutmayan numara veritabanından hiç çıkmaz (G4'teki puan filtresi gibi).
                     m.Participations.Any(p => p.PlayerId == viewerId)
                         && m.Status == MatchStatus.Open
                         && m.StartsAt > phoneCutoff
                         && player.ShowPhoneOnRoster
                         ? player.PhoneNumber
                         : null,
                     // Dilim 22: fotoğrafı olan (tamamlanmış) maçta oynanan yerler; diğerlerinde organizatörün düzeni.
                     m.PlayedLineupSource != null ? participation.PlayedTeam : participation.Team,
                     m.PlayedLineupSource != null ? participation.PlayedLine : participation.Line,
                     m.PlayedLineupSource != null ? participation.PlayedOrder : participation.SlotOrder,
                     // Dilim 16: Id yalnızca organizatöre (düzen ve kadrodan çıkarma onunla); diğerlerine veritabanından çıkmaz.
                     viewerId == m.OrganizerUserId ? participation.PlayerId : null)
                 {
                     // Dilim 22: maç ve MVP sayısı yalnızca kişi seçtiyse (GetMe'deki sayımla aynı).
                     Record = profile.ShowMatchRecord
                         ? new RosterRecordResult(
                             context.Matches.Count(other => other.Status == MatchStatus.Completed
                                 && other.Participations.Any(p => p.PlayerId == participation.PlayerId && p.Attendance == Attendance.Present)),
                             context.Matches.SelectMany(other => other.Mvps).Count(x => x.PlayerId == participation.PlayerId))
                         : null,
                     // Dilim 26 Parti 2 (kadro kartı): yalnızca kadrodaki biri başkasının satırında görür; filtre SQL'de.
                     ParticipationId = participation.PlayerId != viewerId && m.Participations.Any(p => p.PlayerId == viewerId)
                         ? participation.Id
                         : null,
                     FriendId = participation.PlayerId != viewerId
                                && m.Participations.Any(p => p.PlayerId == viewerId)
                                && context.Friendships.Any(f => (f.UserAId == viewerId && f.UserBId == participation.PlayerId)
                                                             || (f.UserAId == participation.PlayerId && f.UserBId == viewerId))
                                && context.ActivePlayerProfiles.Any(p => p.UserId == participation.PlayerId)
                         ? participation.PlayerId
                         : null,
                     FriendRequestSent = participation.PlayerId != viewerId
                                         && m.Participations.Any(p => p.PlayerId == viewerId)
                                         && context.FriendRequests.Any(r => r.SenderId == viewerId && r.RecipientId == participation.PlayerId
                                                                           && r.Status == FriendRequestStatus.Pending),
                     // Dilim 29: forma herkesin gördüğü kadroda (ad gibi).
                     Jersey = profile.JerseyColor != null && profile.JerseyNumber != null
                         ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                         : null,
                 }).ToList(),
                m.Guests.Count(),
                m.Type,
                m.Capacity,
                m.PlayedLineupSource != null ? m.PlayedFormationA : m.FormationA,
                m.PlayedLineupSource != null ? m.PlayedFormationB : m.FormationB,
                // Dilim 17: +1'ler maçtaki sırasıyla; adları zaten kısa ("Eren E.") saklanıyor.
                m.Guests.OrderBy(g => g.Ordinal)
                    .Select(g => m.PlayedLineupSource != null
                        ? new RosterGuestResult(g.Id, g.DisplayName, g.Position, g.PlayedTeam, g.PlayedLine, g.PlayedOrder)
                        : new RosterGuestResult(g.Id, g.DisplayName, g.Position, g.Team, g.Line, g.SlotOrder))
                    .ToList(),
                m.PlayedLineupSource))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<RosterMate?> FindRosterMateAsync(Guid matchId, Guid participationId, Guid actorId, CancellationToken cancellationToken) =>
        (from participation in context.Set<MatchParticipation>()
         join user in context.Users on participation.PlayerId equals user.Id
         where participation.Id == participationId
               && participation.MatchId == matchId
               && context.Set<MatchParticipation>().Any(p => p.MatchId == matchId && p.PlayerId == actorId)
         select new RosterMate(participation.PlayerId, user.ShortName))
        .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, Position>> GetPreferredPositionsAsync(Guid matchId, CancellationToken cancellationToken) =>
        await (from participation in context.Matches.Where(m => m.Id == matchId).SelectMany(m => m.Participations)
               join profile in context.PlayerProfiles on participation.PlayerId equals profile.UserId
               select new { participation.PlayerId, profile.PreferredPosition })
            .ToDictionaryAsync(p => p.PlayerId, p => p.PreferredPosition, cancellationToken);

    public Task<MatchAttendanceSnapshot?> GetAttendanceAsync(Guid matchId, CancellationToken cancellationToken) =>
        context.Matches
            .Where(m => m.Id == matchId)
            .Select(m => new MatchAttendanceSnapshot(
                m.OrganizerUserId,
                m.Status,
                m.CompletedAt,
                (from participation in m.Participations
                 join player in context.Users on participation.PlayerId equals player.Id
                 join profile in context.PlayerProfiles on participation.PlayerId equals profile.UserId
                 orderby participation.PlayerId == m.OrganizerUserId descending, participation.JoinedAt, participation.PlayerId
                 select new AttendanceRowResult(
                     participation.PlayerId,
                     player.ShortName,
                     profile.PreferredPosition,
                     participation.PlayerId == m.OrganizerUserId,
                     participation.Attendance)).ToList()))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<MatchRatingSnapshot?> GetRatingSheetAsync(Guid matchId, Guid raterId, CancellationToken cancellationToken) =>
        context.Matches
            .Where(m => m.Id == matchId)
            .Select(m => new MatchRatingSnapshot(
                m.Status,
                m.CompletedAt,
                (from participation in m.Participations
                 join player in context.Users on participation.PlayerId equals player.Id
                 join profile in context.PlayerProfiles on participation.PlayerId equals profile.UserId
                 orderby participation.PlayerId == m.OrganizerUserId descending, participation.JoinedAt, participation.PlayerId
                 select new RatingSheetRowResult(
                     participation.PlayerId,
                     player.ShortName,
                     profile.PreferredPosition,
                     participation.PlayerId == m.OrganizerUserId,
                     participation.Attendance,
                     // Yalnızca bu puanlayanın verdiği: filtre SQL'de, başkalarının puanı veritabanından hiç çıkmaz.
                     context.Ratings
                         .Where(r => r.MatchId == m.Id && r.RaterId == raterId && r.RateeId == participation.PlayerId)
                         .Select(r => (int?)r.Score)
                         .FirstOrDefault(),
                     // Dilim 22: oynanan yeri ve "az puan alan" sırası için bu maçta kaç puan aldığı (sayı cevaba çıkmaz).
                     participation.PlayedTeam,
                     participation.PlayedLine,
                     participation.PlayedOrder,
                     context.Ratings.Count(r => r.MatchId == m.Id && r.RateeId == participation.PlayerId))).ToList(),
                m.PlayedLineupSource != null,
                m.PlayedFormationA,
                m.PlayedFormationB)
            {
                // Dilim 22: MVP oylaması. Yalnızca bu puanlayanın oyu okunur (filtre SQL'de); başkalarının oyu veritabanından çıkmaz.
                Guests = m.Guests.OrderBy(g => g.Ordinal).Select(g => new MvpGuestRow(g.Id, g.DisplayName)).ToList(),
                MvpRevealedAt = m.MvpRevealedAt,
                MyVotePlayerId = context.MvpVotes.Where(v => v.MatchId == m.Id && v.VoterId == raterId).Select(v => v.CandidatePlayerId).FirstOrDefault(),
                MyVoteGuestId = context.MvpVotes.Where(v => v.MatchId == m.Id && v.VoterId == raterId).Select(v => v.CandidateGuestId).FirstOrDefault(),
                // Karar 42-7: bağlı maçta rakip takımın "geldi" olanları da aday; oylama penceresi ortak.
                IsPaired = m.PairingId != null,
                Opponent = context.Matches.Where(o => m.PairingId != null && o.PairingId == m.PairingId && o.Id != m.Id)
                    .Select(o => new OpponentMvpRow(
                        o.CompletedAt, context.Squads.Where(s => s.Id == o.SquadId).Select(s => s.Name).FirstOrDefault() ?? "",
                        (from participation in o.Participations
                         join player in context.Users on participation.PlayerId equals player.Id
                         where participation.Attendance == Attendance.Present
                         orderby participation.JoinedAt, participation.PlayerId
                         select new MvpGuestRow(participation.PlayerId, player.ShortName)).ToList(),
                        o.Guests.OrderBy(x => x.Ordinal).Select(x => new MvpGuestRow(x.Id, x.DisplayName)).ToList()))
                    .FirstOrDefault(),
            })
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>Haversine'in kullandığı ortalama Dünya yarıçapı (km).</summary>
    internal const double EarthRadiusKm = 6371.0;

    private const double DegreesToRadians = Math.PI / 180;

    public async Task<IReadOnlyList<MatchSearchRow>> SearchAsync(MatchSearchCriteria criteria, CancellationToken cancellationToken)
    {
        var viewerId = criteria.ViewerId;
        var heldAfter = criteria.Now + WeeklyMatches.SpotsHeldUntil;
        var located = Locate(Joinable(criteria.Now, criteria.From, criteria.Until, criteria.Tempo), criteria.Area);

        // Tempo seçildiyse (Karar 42) önce o tempodakiler, temposu yazılmamışlar en sonda. Uzaklığı olan arama yakından uzağa, ötekiler
        // en erkenden.
        var untaggedLast = criteria.Tempo is not null;
        var ordered = criteria.Area is NearPoint or AroundDistrict
            ? located.OrderBy(x => untaggedLast && x.Match.Tempo == null).ThenBy(x => x.Km).ThenBy(x => x.Match.StartsAt).ThenBy(x => x.Match.Id)
            : located.OrderBy(x => untaggedLast && x.Match.Tempo == null).ThenBy(x => x.Match.StartsAt).ThenBy(x => x.Match.Id);

        // Projeksiyon satır içinde yazılır: bir yardımcı metoda (Row(m)) verilseydi EF onu SQL'e çeviremez, maçı
        // belleğe çekip metodu C#'ta çalıştırırdı; yüklenmemiş kadronun Count()'u sessizce 0 olurdu.
        // Sayfalama da SQL'de (OFFSET/LIMIT): yalnızca bu sayfanın satırları belleğe gelir.
        return await ordered
            .Skip(criteria.Skip)
            .Take(criteria.Take)
            .Select(x => new MatchSearchRow(
                x.Match.Id, x.Match.Type, x.Match.StartsAt, x.Match.Capacity, x.Match.Guests.Count(), x.Match.Participations.Count(),
                x.Match.Venue!.Id, x.Match.Venue.Name, x.Match.Venue.District!.Name, x.Km,
                // Arayanın gerçekleri (rozet, Dilim 13).
                new MatchViewerRow(
                    x.Match.OrganizerUserId == viewerId,
                    x.Match.Participations.Any(p => p.PlayerId == viewerId),
                    context.MatchRequests
                        .Where(r => r.MatchId == x.Match.Id && r.PlayerId == viewerId && r.Status == RequestStatus.Pending)
                        .Select(r => (Guid?)r.Id).FirstOrDefault(),
                    context.MatchRequests
                        .Where(r => r.MatchId == x.Match.Id && r.PlayerId == viewerId && r.Status == RequestStatus.Pending)
                        .Select(r => (RequestType?)r.Type).FirstOrDefault(),
                    context.MatchRequests.Any(r => r.MatchId == x.Match.Id && r.PlayerId == viewerId
                        && r.Type == RequestType.Application && r.Status == RequestStatus.Rejected),
                    false, // IsPresent: arama yalnızca ilişkiye bakar
                    context.MatchRequests.Any(r => r.MatchId == x.Match.Id && r.PlayerId == viewerId
                        && r.Status == RequestStatus.Removed)))
            {
                PricePerPlayer = x.Match.PricePerPlayer,
                Tempo = x.Match.Tempo,
                Squad = context.Squads.Where(s => s.Id == x.Match.SquadId)
                    .Select(s => new Halisaha.Application.Queries.Squads.SquadBadge(s.Id, s.Name, s.Color)).FirstOrDefault(),
                HeldSpots = x.Match.StartsAt > heldAfter
                    ? context.MatchRequests.Count(r => r.MatchId == x.Match.Id && r.Source == RequestSource.Weekly && r.Status == RequestStatus.Pending)
                    : 0,
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MatchStartCount>> CountStartsAsync(
        SearchArea area, DateTimeOffset now, DateTimeOffset until, Tempo? tempo, CancellationToken cancellationToken)
    {
        var heldAfter = now + WeeklyMatches.SpotsHeldUntil;
        return await Locate(Joinable(now, from: null, until, tempo), area)
            .Select(x => new
            {
                x.Match.StartsAt,
                Missing = x.Match.Capacity - x.Match.Guests.Count() - x.Match.Participations.Count()
                    - (x.Match.StartsAt > heldAfter
                        ? context.MatchRequests.Count(r => r.MatchId == x.Match.Id && r.Source == RequestSource.Weekly && r.Status == RequestStatus.Pending)
                        : 0),
            })
            .GroupBy(x => x.StartsAt)
            .Select(g => new MatchStartCount(g.Key, g.Count(), g.Sum(x => x.Missing)))
            .ToListAsync(cancellationToken);
    }

    public async Task<DistrictCentre?> GetDistrictCentreAsync(int districtId, CancellationToken cancellationToken) =>
        await context.Venues
            .Where(v => v.DistrictId == districtId && v.IsActive)
            .GroupBy(v => v.DistrictId)
            .Select(g => new DistrictCentre(g.Average(v => v.Latitude), g.Average(v => v.Longitude)))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Katılınabilir maç = MatchStates.Of'un "Open" dediği maç: statü açık, başlamamış (now &lt; StartsAt), boş yer var. C# fonksiyonu
    /// SQL'e çevrilemez; boş yer formülü (Match.CountMissing > 0) burada SQL olarak tekrar yazılıyor. İkisinin aynı kalması sınır
    /// testleriyle bağlı (MatchSearchTests: tam dolu gelmez, 1 boş yer gelir). Sahası pasif maç da gelmez: kapanmış sahadaki maça
    /// kimseyi yönlendirmeyiz. Dilim 35: haftalık soruya cevap bekleyenin yeri maça 48 saat kalana dek dolu sayılır
    /// (WeeklyMatches.AreSpotsHeld'in SQL'i). Liste ve gün sayıları (Dilim 34) aynı tanımı kullanır: çipteki sayı listedekiyle aynı.
    /// </summary>
    private IQueryable<Match> Joinable(DateTimeOffset now, DateTimeOffset? from, DateTimeOffset? until, Tempo? tempo)
    {
        var heldAfter = now + WeeklyMatches.SpotsHeldUntil;
        var joinable = context.Matches.Where(m =>
            m.Status == MatchStatus.Open
            && m.IsListed // Karar 42: takım maçı, yönetici boş yeri ilana çıkarana kadar görünmez
            && m.StartsAt > now
            && m.Capacity > m.Guests.Count() + m.Participations.Count()
                + (m.StartsAt > heldAfter
                    ? context.MatchRequests.Count(r => r.MatchId == m.Id && r.Source == RequestSource.Weekly && r.Status == RequestStatus.Pending)
                    : 0)
            && m.Venue!.IsActive);

        if (tempo is { } wanted)
        {
            joinable = joinable.Where(m => m.Tempo == wanted || m.Tempo == null);
        }

        if (from is { } start)
        {
            joinable = joinable.Where(m => m.StartsAt >= start);
        }

        return until is { } end ? joinable.Where(m => m.StartsAt < end) : joinable;
    }

    private IQueryable<LocatedMatch> Locate(IQueryable<Match> matches, SearchArea area) => area switch
    {
        InDistrict district => matches
            .Where(m => m.Venue!.DistrictId == district.DistrictId)
            .Select(m => new LocatedMatch { Match = m, Km = null }),
        NearPoint near => Within(matches, near.Latitude, near.Longitude, near.RadiusKm),
        AroundDistrict around => Within(
            matches.Where(m => m.Venue!.DistrictId != around.DistrictId), around.Centre.Latitude, around.Centre.Longitude, around.RadiusKm),
        RestOfProvince rest => matches
            .Where(m => m.Venue!.DistrictId != rest.DistrictId
                        && m.Venue.District!.ProvinceId == context.Districts
                            .Where(d => d.Id == rest.DistrictId).Select(d => (int?)d.ProvinceId).FirstOrDefault())
            .Select(m => new LocatedMatch { Match = m, Km = null }),
        _ => throw new ArgumentOutOfRangeException(nameof(area), area, "Unknown search area."),
    };

    private static IQueryable<LocatedMatch> Within(IQueryable<Match> matches, double latitude, double longitude, double radiusKm)
    {
        // 1) Kutu: enlem/boylam aralığı. Ucuz bir ön eleme; Haversine yalnızca kutunun içindeki sahalar için çalışır.
        //    Kutu çemberi tam içine alır (boylam payı asin ile; r/(R·cos φ) yaklaşımı çemberin kenarını kaçırabilirdi).
        var angularRadius = radiusKm / EarthRadiusKm;
        var latitudeDelta = angularRadius / DegreesToRadians;
        var sinRatio = Math.Sin(angularRadius) / Math.Cos(latitude * DegreesToRadians);
        var longitudeDelta = sinRatio >= 1 ? 180 : Math.Asin(sinRatio) / DegreesToRadians;
        var (minLatitude, maxLatitude) = (latitude - latitudeDelta, latitude + latitudeDelta);
        var (minLongitude, maxLongitude) = (longitude - longitudeDelta, longitude + longitudeDelta);

        var latitudeRadians = latitude * DegreesToRadians;
        var longitudeRadians = longitude * DegreesToRadians;
        var cosLatitude = Math.Cos(latitudeRadians);

        // 2) Haversine: iki nokta arasındaki büyük çember mesafesi. Npgsql Math.Sin/Cos/Asin/Sqrt/Pow'u SQL'e çevirir;
        //    mesafe veritabanında hesaplanır, WHERE ve ORDER BY de orada çalışır.
        return matches
            .Where(m => m.Venue!.Latitude >= minLatitude && m.Venue.Latitude <= maxLatitude
                        && m.Venue.Longitude >= minLongitude && m.Venue.Longitude <= maxLongitude)
            .Select(m => new LocatedMatch
            {
                Match = m,
                Km = 2 * EarthRadiusKm * Math.Asin(Math.Sqrt(
                    Math.Pow(Math.Sin((m.Venue!.Latitude * DegreesToRadians - latitudeRadians) / 2), 2)
                    + cosLatitude * Math.Cos(m.Venue.Latitude * DegreesToRadians)
                      * Math.Pow(Math.Sin((m.Venue.Longitude * DegreesToRadians - longitudeRadians) / 2), 2))),
            })
            .Where(x => x.Km <= radiusKm);
    }

    /// <summary>Maç ve (konumla aranıyorsa) uzaklığı: sıralama ve projeksiyon bölgeden bağımsız, bir kez yazılsın.</summary>
    private sealed class LocatedMatch
    {
        public required Match Match { get; init; }

        public required double? Km { get; init; }
    }
}
