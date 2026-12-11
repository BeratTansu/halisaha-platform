using FluentValidation;
using Halisaha.Application.Commands.Me;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Commands.Me;

/// <summary>Dilim 22, N22-5/6: profil soruları. Şekil → kim (profil) → transaction: domain doğrular ve seviyeyi hesaplar.</summary>
public class SubmitAssessmentHandlerTests
{
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 15, 30, 0, TimeSpan.Zero);

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeUserQueries _users = new();
    private readonly FakePlayerProfileRepository _profiles;
    private readonly PlayerProfile _mertsProfile = new(Mert, Position.Midfielder, 34023);

    public SubmitAssessmentHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _profiles = new FakePlayerProfileRepository(_log, _unitOfWork);
        _profiles.Stored[Mert] = _mertsProfile;
    }

    private SubmitAssessmentHandler Handler =>
        new(new SubmitAssessmentCommandValidator(), _users, _profiles, _unitOfWork, new FixedTimeProvider(Now));

    // Forvet örneği (sonuç ekranı): hız 4, şut 5, pas 3, teknik 4, defans 2 → 4,2 → 4.
    private static Dictionary<AssessmentQuestion, int> Answers() => new()
    {
        [AssessmentQuestion.Pace] = 3,
        [AssessmentQuestion.Shooting] = 4,
        [AssessmentQuestion.Passing] = 2,
        [AssessmentQuestion.Technique] = 3,
        [AssessmentQuestion.Defending] = 1,
        [AssessmentQuestion.Frequency] = 3,
        [AssessmentQuestion.TeamHistory] = 1,
    };

    private static SubmitAssessmentCommand Valid(Position? position = Position.Forward, PlayingSide? side = PlayingSide.Center) =>
        new(Mert, position, side, Position.Midfielder, Answers());

    [Fact]
    public async Task Answers_ChangeTheProfile_InsideOneTransaction_AndTheCalculationComesBack()
    {
        var result = await Handler.HandleAsync(Valid(), CancellationToken.None);

        Assert.Equal((Position.Forward, PlayingSide.Center, (Position?)Position.Midfielder, 4),
            (_mertsProfile.PreferredPosition, _mertsProfile.Side, _mertsProfile.SecondaryPosition, _mertsProfile.SkillLevel));
        Assert.Equal(Now, _mertsProfile.AssessedAt);
        Assert.Equal(["uow.begin", "profiles.get (in transaction)", "uow.commit"], _log.Calls);

        Assert.False(result.IsPending);
        Assert.Equal((4, 4.2m), (result.SkillLevel, result.Calculation!.WeightedAverage));
        Assert.Equal([4, 5, 3, 4, 2], result.Attributes.Select(a => a.Value));
        Assert.Equal(7, result.Answers.Count);
    }

    [Theory]
    [InlineData(nameof(SubmitAssessmentCommand.PreferredPosition))]
    [InlineData(nameof(SubmitAssessmentCommand.Side))]
    [InlineData(nameof(SubmitAssessmentCommand.Answers))]
    public async Task MissingField_Is400_OnTheField_AndNothingIsRead(string field)
    {
        var command = field switch
        {
            nameof(SubmitAssessmentCommand.PreferredPosition) => Valid(position: null),
            nameof(SubmitAssessmentCommand.Side) => Valid(side: null),
            _ => Valid() with { Answers = null },
        };

        var exception = await Assert.ThrowsAsync<ValidationException>(() => Handler.HandleAsync(command, CancellationToken.None));

        Assert.Equal(field, Assert.Single(exception.Errors).PropertyName);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task WithoutAPlayerProfile_Is403_BeforeTheTransaction()
    {
        _users.HasPlayerProfile = false;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal(("profile.required", DomainErrorKind.Forbidden), (exception.Code, exception.Kind));
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task DomainRejection_RollsBack_AndTheLevelStays()
    {
        // Kaleci seçip kalecilik cevabı göndermeyen: 400, hat ve geçici seviye (3) kalır.
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Handler.HandleAsync(Valid(position: Position.Goalkeeper), CancellationToken.None));

        Assert.Equal("assessment.missing_answer", exception.Code);
        Assert.Equal((Position.Midfielder, 3), (_mertsProfile.PreferredPosition, _mertsProfile.SkillLevel));
        Assert.Equal(["uow.begin", "profiles.get (in transaction)", "uow.rollback"], _log.Calls);
    }
}

public class GetAssessmentHandlerTests
{
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private readonly FakeUserQueries _users = new();

    [Fact]
    public async Task NeverAnswered_IsPending_WithoutACalculation()
    {
        _users.Assessment = new AssessmentSnapshot(Position.Goalkeeper, PlayingSide.Any, null, 4, null, new Dictionary<AssessmentQuestion, int>());

        var result = await new GetAssessmentHandler(_users).HandleAsync(new GetAssessmentQuery(Mert), CancellationToken.None);

        Assert.True(result.IsPending);
        Assert.Null(result.Calculation);
        Assert.Equal(6, result.Attributes.Count); // kaleci: beş özellik + kalecilik, hepsi 4
        Assert.All(result.Attributes, a => Assert.Equal(4, a.Value));
        Assert.Equal(Mert, _users.ReceivedUserId);
    }

    [Fact]
    public async Task WithoutAProfile_Is403()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            new GetAssessmentHandler(_users).HandleAsync(new GetAssessmentQuery(Mert), CancellationToken.None));

        Assert.Equal("profile.required", exception.Code);
    }
}
