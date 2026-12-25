using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Queries.Opponents;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Squads;

/// <summary>
/// "Takım bul"daki kart: üye listesi yok, yalnızca sayı ve kaptan "Ad S.". <c>ApplicationId</c> bekleyen başvurum; <c>PlayedRecently</c>
/// son 14 günde bu takımla oynadım (ilanı kapalı olsa da görünür).
/// </summary>
/// <param name="Positions">Aranan mevkiler; ilan kapalıysa boş.</param>
public sealed record SeekingSquadResult(
    SquadBadge Squad, string DistrictName, int MemberCount, string CaptainName, Tempo? Tempo, IReadOnlyList<PositionSet> Positions, bool IsMine,
    bool PlayedRecently, Guid? ApplicationId, bool CanApply);

/// <param name="Level">3 sayılan puandan sonra (arkadaş profilindeki kural); öncesinde ve profil gizliyse <c>null</c>.</param>
public sealed record SquadApplicantResult(
    Guid Id, Guid PlayerId, string DisplayName, Position Position, JerseySummary? Jersey, int? Level, bool PlayedWithUs, DateTimeOffset SentAt);

/// <summary>Son 14 günde takımın maçında dışarıdan oynayan.</summary>
public sealed record SquadGuestResult(
    Guid PlayerId, string DisplayName, Position Position, JerseySummary? Jersey, int? Level, DateTimeOffset PlayedAt, bool IsInvited);

/// <summary>"Topçu arıyoruz" sayfası; yalnızca yöneticilere. İlan kapalıysa <c>Until</c> boş.</summary>
public sealed record SquadApplicationsResult(
    SquadBadge Squad, IReadOnlyList<PositionSet> Positions, DateTimeOffset? Until, int FreeSpots, IReadOnlyList<SquadApplicantResult> Applications,
    IReadOnlyList<SquadGuestResult> Guests);

/// <summary>Veritabanından gelen hâli: seviye kuralı handler'da.</summary>
public sealed record SquadPersonRow(
    Guid? ApplicationId, Guid PlayerId, string DisplayName, Position Position, JerseySummary? Jersey, int SkillLevel, bool ShowsLevel, bool Flag,
    DateTimeOffset At);

public sealed record SquadApplicationsRow(
    SquadBadge Squad, PositionSet Positions, DateTimeOffset? Until, int MemberCount, IReadOnlyList<SquadPersonRow> Applications,
    IReadOnlyList<SquadPersonRow> Guests);

public sealed record SearchSquadsQuery(Guid ActorId, int? DistrictId);

/// <summary>İlçenin ilinde topçu arayan takımlar: önce birlikte oynadıklarım, sonra ilçedekiler, sonra en yeni ilan. 400 ilçe yok.</summary>
public sealed class SearchSquadsHandler(ISquadQueries squads, TimeProvider timeProvider)
{
    public const int MaxListed = 100;

    public Task<IReadOnlyList<SeekingSquadResult>> HandleAsync(SearchSquadsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.DistrictId is { } districtId
            ? squads.SearchSeekingAsync(districtId, query.ActorId, timeProvider.GetUtcNow(), MaxListed, cancellationToken)
            : throw DomainException.Validation("squads.district_required", "Choose a district.");
    }
}

public sealed record GetSquadApplicationsQuery(Guid ActorId, Guid SquadId);

/// <summary>403 <c>squad.not_manager</c>, 404 üye değil.</summary>
public sealed class GetSquadApplicationsHandler(ISquadQueries squads, IPlayerStatsQueries stats, TimeProvider timeProvider)
{
    public async Task<SquadApplicationsResult> HandleAsync(GetSquadApplicationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await SquadAccess.EnsureManagerAsync(squads, query.SquadId, query.ActorId, cancellationToken);
        var row = await squads.GetApplicationsAsync(query.SquadId, timeProvider.GetUtcNow(), cancellationToken);
        // Profili gizli olanın puanı hiç okunmaz, seviyesi de bu yüzden boş kalır.
        var people = row.Applications.Concat(row.Guests).Where(p => p.ShowsLevel).Select(p => p.PlayerId).Distinct().ToList();
        var snapshots = await stats.GetAsync(people, cancellationToken);

        int? LevelOf(SquadPersonRow person) => snapshots.TryGetValue(person.PlayerId, out var s)
            ? FriendshipPolicy.VisibleLevel(person.SkillLevel, s.RatingAverage, s.RatingCount)
            : null;

        return new SquadApplicationsResult(
            row.Squad, PositionSets.Singles(row.Positions), row.Until, Math.Max(0, Squad.MaxMembers - row.MemberCount),
            [.. row.Applications.Select(p => new SquadApplicantResult(
                p.ApplicationId!.Value, p.PlayerId, p.DisplayName, p.Position, p.Jersey, LevelOf(p), p.Flag, p.At))],
            [.. row.Guests.Select(p => new SquadGuestResult(p.PlayerId, p.DisplayName, p.Position, p.Jersey, LevelOf(p), p.At, p.Flag))]);
    }
}

/// <summary>Mevki kümesi dışarı liste olarak çıkar; hepsi seçiliyse tek "Any" (müsaitlikteki biçim).</summary>
public static class PositionSets
{
    public static IReadOnlyList<PositionSet> Singles(PositionSet positions) =>
        positions == PositionSet.Any
            ? [PositionSet.Any]
            : [.. Enum.GetValues<Position>().Select(AvailabilityWindow.Of).Where(p => (positions & p) != 0)];
}
