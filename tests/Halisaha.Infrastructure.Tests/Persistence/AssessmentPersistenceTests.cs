using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Infrastructure.Persistence.Queries;
using Halisaha.Infrastructure.Persistence.Repositories;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 22 (N22-5): profil soruları profilin satırları. Repository'den gelen profil cevaplarıyla gelir (Include
/// gerekmez); yeniden cevaplamak aynı anahtarı silip eklemeden güncellenir; hesap silinince cevaplar gider. Her şey ayrı
/// bir context'ten okunur.
/// </summary>
[Collection(PostgresCollection.Name)]
public class AssessmentPersistenceTests(PostgresFixture fixture)
{
    private static readonly DateTimeOffset Now = TestClock.Now;
    private readonly GraphBuilder _graph = new(fixture);

    private static Dictionary<AssessmentQuestion, int> Answers(int pace, int? goalkeeping = null)
    {
        var answers = new Dictionary<AssessmentQuestion, int>
        {
            [AssessmentQuestion.Pace] = pace,
            [AssessmentQuestion.Shooting] = 4,
            [AssessmentQuestion.Passing] = 2,
            [AssessmentQuestion.Technique] = 3,
            [AssessmentQuestion.Defending] = 1,
            [AssessmentQuestion.Frequency] = 3,
            [AssessmentQuestion.TeamHistory] = 1,
        };
        if (goalkeeping is { } gk)
        {
            answers[AssessmentQuestion.Goalkeeping] = gk;
        }

        return answers;
    }

    private async Task SubmitAsync(Guid userId, Position primary, PlayingSide side, Position? secondary, Dictionary<AssessmentQuestion, int> answers)
    {
        await using var context = fixture.CreateContext();
        var profile = await new PlayerProfileRepository(context).GetAsync(userId, CancellationToken.None);
        profile!.SubmitAssessment(primary, side, secondary, answers, Now);
        await context.SaveChangesAsync();
    }

    private async Task<PlayerProfile> LoadAsync(Guid userId)
    {
        await using var context = fixture.CreateContext();
        return (await new PlayerProfileRepository(context).GetAsync(userId, CancellationToken.None))!;
    }

    [Fact]
    public async Task Answers_RoundTrip_WithLinesAndTheComputedLevel()
    {
        var mert = await _graph.CreatePlayerAsync(await _graph.CreateDistrictAsync());

        await SubmitAsync(mert, Position.Forward, PlayingSide.Right, Position.Midfielder, Answers(3));

        var profile = await LoadAsync(mert);
        Assert.Equal(7, profile.AssessmentAnswers.Count);
        Assert.False(profile.IsAssessmentPending);
        Assert.Equal((Position.Forward, PlayingSide.Right, (Position?)Position.Midfielder, 4),
            (profile.PreferredPosition, profile.Side, profile.SecondaryPosition, profile.SkillLevel));
        Assert.Equal(Now, profile.AssessedAt);
    }

    [Fact]
    public async Task AnsweringAgain_UpdatesRowsInPlace_AndDeletesTheOneNoLongerAsked()
    {
        // Kaleci Emre forvete geçer: kalecilik satırı silinir, hız satırı aynı anahtarla güncellenir. Silip yeniden
        // eklemek aynı SaveChanges'ta "aynı anahtar iki kez izleniyor" hatası verirdi.
        var emre = await _graph.CreatePlayerAsync(await _graph.CreateDistrictAsync());
        await SubmitAsync(emre, Position.Goalkeeper, PlayingSide.Any, null, Answers(1, goalkeeping: 4));

        await SubmitAsync(emre, Position.Forward, PlayingSide.Left, null, Answers(4));

        await using var context = fixture.CreateContext();
        var rows = await context.Database
            .SqlQuery<int>($"""SELECT "Question" AS "Value" FROM "PlayerAssessmentAnswers" WHERE "UserId" = {emre} ORDER BY 1""")
            .ToListAsync();
        Assert.Equal([1, 2, 3, 4, 5, 7, 8], rows);
        Assert.Equal(4, (await LoadAsync(emre)).AssessmentAnswers.Single(a => a.Question == AssessmentQuestion.Pace).Answer);
    }

    [Fact]
    public async Task ExistingProfile_HasNoSideAndIsPending()
    {
        // Migration öncesi profil gibi: hiç cevap yok, taraf varsayılan (0 = fark etmez), seviye eskiden seçilen.
        var ahmet = await _graph.CreatePlayerAsync(await _graph.CreateDistrictAsync());

        var profile = await LoadAsync(ahmet);

        Assert.True(profile.IsAssessmentPending);
        Assert.Equal((PlayingSide.Any, (Position?)null), (profile.Side, profile.SecondaryPosition));
        Assert.Empty(profile.AssessmentAnswers);
    }

    [Fact]
    public async Task DeletingTheAccount_DeletesTheAnswers()
    {
        var deniz = await _graph.CreatePlayerAsync(await _graph.CreateDistrictAsync());
        await SubmitAsync(deniz, Position.Defender, PlayingSide.Center, null, Answers(2));

        await using (var context = fixture.CreateContext())
        {
            var profile = await new PlayerProfileRepository(context).GetAsync(deniz, CancellationToken.None);
            profile!.MarkDeleted(Now);
            await context.SaveChangesAsync();
        }

        await using var check = fixture.CreateContext();
        Assert.Equal(0, await check.Database
            .SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM "PlayerAssessmentAnswers" WHERE "UserId" = {deniz}""")
            .SingleAsync());
    }

    [Fact]
    public async Task AssessmentQuery_ReturnsTheRawAnswers_AndNothingForADeletedAccount()
    {
        var district = await _graph.CreateDistrictAsync();
        var (mert, deniz) = (await _graph.CreatePlayerAsync(district), await _graph.CreatePlayerAsync(district));
        await SubmitAsync(mert, Position.Forward, PlayingSide.Right, null, Answers(3));
        await using (var context = fixture.CreateContext())
        {
            (await new PlayerProfileRepository(context).GetAsync(deniz, CancellationToken.None))!.MarkDeleted(Now);
            await context.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext();
        var snapshot = await new UserQueries(read).GetAssessmentAsync(mert, CancellationToken.None);

        Assert.NotNull(snapshot);
        Assert.Equal((Position.Forward, PlayingSide.Right, 4, Now), (snapshot.PreferredPosition, snapshot.Side, snapshot.SkillLevel, snapshot.AssessedAt));
        Assert.Equal(3, snapshot.Answers[AssessmentQuestion.Pace]);
        Assert.Null(await new UserQueries(read).GetAssessmentAsync(deniz, CancellationToken.None));
        Assert.Null(await new UserQueries(read).GetAssessmentAsync(Guid.NewGuid(), CancellationToken.None));
    }
}
