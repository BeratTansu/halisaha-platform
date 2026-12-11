using FluentValidation;
using Halisaha.Application.Commands.Ratings;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Ratings;

/// <summary>Puan verme (Dilim 9): şekil önce, sonra KİLİTSİZ okuma → geçmiş → RatingPolicy → ekle, tek transaction.</summary>
public class RatePlayerHandlerTests
{
    private static readonly DateTimeOffset StartsAt = new(2026, 12, 3, 17, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CompletedAt = StartsAt.AddHours(2);
    private static readonly Guid Ahmet = Guid.Parse("b0000000-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("b0000000-0000-4000-8000-000000000002");
    private static readonly Guid Can = Guid.Parse("b0000000-0000-4000-8000-000000000004");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly FakeRatingRepository _ratings;
    private readonly Match _match = Match.Create(Ahmet, 7, MatchType.Mixed, StartsAt, 14, 0, null, StartsAt.AddDays(-1));

    public RatePlayerHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork) { Stored = _match };
        _ratings = new FakeRatingRepository(_log, _unitOfWork);
        foreach (var player in new[] { Mert, Can })
        {
            RequestPolicy.Accept(_match, RequestPolicy.Apply(_match, player, [], StartsAt.AddHours(-5)), Ahmet, StartsAt.AddHours(-4));
        }

        _match.CompleteAsOneTeam(Ahmet, CompletedAt); // Ahmet kalede: ona yalnızca Kalecilik
        _match.RecordAttendance(Ahmet, Mert, Attendance.Present, CompletedAt);
        _match.RecordAttendance(Ahmet, Can, Attendance.Absent, CompletedAt);
    }

    [Fact]
    public async Task Rate_WritesOneRating_WithoutTakingTheMatchLock()
    {
        var id = await Handler(CompletedAt.AddHours(1)).HandleAsync(new RatePlayerCommand(Mert, _match.Id, Ahmet, 4, Keeper(4)), CancellationToken.None);

        var rating = Assert.Single(_ratings.Stored);
        Assert.Equal((id, Mert, Ahmet, 4), (rating.Id, rating.RaterId, rating.RateeId, rating.Score));
        Assert.Equal(
            ["uow.begin", "matches.read (in transaction)", "ratings.history (in transaction)", "ratings.add (in transaction)", "uow.commit"],
            _log.Calls);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Rate_AMissingField_Is400_BeforeTheDatabase(bool hasRatee, bool hasScore)
    {
        await Assert.ThrowsAsync<ValidationException>(() => Handler(CompletedAt.AddHours(1)).HandleAsync(
            new RatePlayerCommand(Mert, _match.Id, hasRatee ? Ahmet : null, hasScore ? 4 : null), CancellationToken.None));

        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task Rate_TheSamePlayerTwice_Is409_FromTheHistory()
    {
        var handler = Handler(CompletedAt.AddHours(1));
        await handler.HandleAsync(new RatePlayerCommand(Mert, _match.Id, Ahmet, 4, Keeper(4)), CancellationToken.None);

        var again = await Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(new RatePlayerCommand(Mert, _match.Id, Ahmet, 5, Keeper(5)), CancellationToken.None));

        Assert.Equal("rating.already_rated", again.Code);
        Assert.Equal(4, Assert.Single(_ratings.Stored).Score); // puan değişmez
    }

    [Fact]
    public async Task Rate_UnknownMatch404_Outsider403_AbsentRater409_AfterSevenDays409()
    {
        var unknown = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(CompletedAt.AddHours(1)).HandleAsync(new RatePlayerCommand(Mert, Guid.NewGuid(), Ahmet, 4, Keeper(4)), CancellationToken.None));
        var outsider = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(CompletedAt.AddHours(1)).HandleAsync(new RatePlayerCommand(Guid.NewGuid(), _match.Id, Ahmet, 4, Keeper(4)), CancellationToken.None));
        var absent = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(CompletedAt.AddHours(1)).HandleAsync(new RatePlayerCommand(Can, _match.Id, Ahmet, 4, Keeper(4)), CancellationToken.None));
        var late = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(CompletedAt + MatchRules.RatingWindow + TimeSpan.FromMinutes(1)).HandleAsync(new RatePlayerCommand(Mert, _match.Id, Ahmet, 4, Keeper(4)), CancellationToken.None));

        Assert.Equal(
            ("match.not_found", "rating.not_participant", "rating.rater_not_present", "rating.window_closed"),
            (unknown.Code, outsider.Code, absent.Code, late.Code));
        Assert.Empty(_ratings.Stored);
    }

    // Dilim 22: özellikler puanla birlikte yazılır, "değiştirildi mi" ile; gelmeyen "değiştirildi" hayır sayılır.
    [Fact]
    public async Task Rate_StoresTheAttributes_WithWhetherTheyWereChanged()
    {
        await Handler(CompletedAt.AddHours(1)).HandleAsync(
            new RatePlayerCommand(Mert, _match.Id, Ahmet, 4, [new AttributeRatingEntry(PlayerAttribute.Goalkeeping, 5, null)]),
            CancellationToken.None);
        await Handler(CompletedAt.AddHours(1)).HandleAsync(
            new RatePlayerCommand(Ahmet, _match.Id, Mert, 3, [.. PlayerAssessment.FieldAttributes.Select(a => new AttributeRatingEntry(a, 3, a == PlayerAttribute.Pace))]),
            CancellationToken.None);

        var keeper = Assert.Single(_ratings.Stored[0].Attributes);
        Assert.Equal((PlayerAttribute.Goalkeeping, 5, false), (keeper.Attribute, keeper.Value, keeper.Changed));
        Assert.Equal([PlayerAttribute.Pace], _ratings.Stored[1].Attributes.Where(a => a.Changed).Select(a => a.Attribute));
    }

    [Fact]
    public async Task Rate_AnAttributeWithoutAValue_Is400_BeforeTheDatabase()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Handler(CompletedAt.AddHours(1)).HandleAsync(
            new RatePlayerCommand(Mert, _match.Id, Ahmet, 4, [new AttributeRatingEntry(PlayerAttribute.Goalkeeping, null, false)]),
            CancellationToken.None));

        Assert.Empty(_log.Calls);
    }

    private static IReadOnlyList<AttributeRatingEntry?> Keeper(int value) => [new AttributeRatingEntry(PlayerAttribute.Goalkeeping, value, false)];

    private RatePlayerHandler Handler(DateTimeOffset now) =>
        new(new RatePlayerCommandValidator(), _matches, _ratings, _unitOfWork, new FixedTimeProvider(now));
}
