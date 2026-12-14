using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>
/// Dilim 26 Parti 2: askıya alma ve kaldırma. Mert'i Ahmet ve Emre bildirmiş; admin Mert'i askıya alır, açık bildirimler incelendi olur
/// ve dayanak olarak kayda geçer. Kaldırınca profil olduğu gibi geri gelir.
/// </summary>
public class SuspensionPolicyTests
{
    private static readonly Guid Admin = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid Mert = TestData.Mert;
    private static readonly DateTimeOffset Now = TestData.Now;

    private static PlayerProfile Profile(Guid? userId = null) => new(userId ?? Mert, Position.Forward, 1);

    private static Report ReportAbout(Guid reporter, Guid reported) =>
        ReportPolicy.Create(reporter, reported, ReportReason.Harassment, null, true, false, 0, Now.AddDays(-1));

    private static DomainException Fails(Action action) => Assert.Throws<DomainException>(action);

    [Fact]
    public void Suspend_MarksTheProfile_ReviewsTheOpenReports_AndKeepsThemAsTheBasis()
    {
        var profile = Profile();
        var fromAhmet = ReportAbout(TestData.Organizer, Mert);
        var fromEmre = ReportAbout(TestData.Emre, Mert);

        var suspension = SuspensionPolicy.Suspend(profile, Admin, "  İki bildirim,\nküfür. ", [fromAhmet, fromEmre], Now);

        Assert.Equal((Now, false, true), (profile.SuspendedAt!.Value, profile.IsActive, profile.IsSuspended));
        Assert.Equal((Mert, (Guid?)Admin, Now, "İki bildirim, küfür.", true), (suspension.UserId, suspension.SuspendedById, suspension.SuspendedAt, suspension.Note, suspension.IsActive));
        Assert.Equal(new[] { fromAhmet.Id, fromEmre.Id }.Order(), suspension.ReportIds);
        Assert.All([fromAhmet, fromEmre], r => Assert.Equal((Now, (Guid?)Admin), (r.ReviewedAt!.Value, r.ReviewedById)));
    }

    [Fact]
    public void Suspend_WithoutReports_IsAllowed()
    {
        var suspension = SuspensionPolicy.Suspend(Profile(), Admin, "Sahte hesap.", [], Now);

        Assert.Empty(suspension.ReportIds);
    }

    [Fact]
    public void Order_Note_ThenState()
    {
        var deleted = Profile();
        deleted.MarkDeleted(Now);
        var tooLong = new string('x', SuspensionPolicy.MaxNoteLength + 1);

        Assert.Equal("suspension.note_required", Fails(() => SuspensionPolicy.Suspend(deleted, Admin, " \n\t ", [], Now)).Code);
        Assert.Equal("suspension.note_required", Fails(() => SuspensionPolicy.Suspend(deleted, Admin, null, [], Now)).Code);
        Assert.Equal("suspension.note_too_long", Fails(() => SuspensionPolicy.Suspend(deleted, Admin, tooLong, [], Now)).Code);
        Assert.Equal("profile.deleted", Fails(() => SuspensionPolicy.Suspend(deleted, Admin, "x", [], Now)).Code);
        Assert.NotNull(SuspensionPolicy.Suspend(Profile(), Admin, new string('x', SuspensionPolicy.MaxNoteLength), [], Now));
    }

    [Fact]
    public void Suspend_Twice_Is409_AndChangesNothing()
    {
        var profile = Profile();
        SuspensionPolicy.Suspend(profile, Admin, "İlk.", [], Now);
        var later = ReportAbout(TestData.Emre, Mert);

        var error = Fails(() => SuspensionPolicy.Suspend(profile, Admin, "İkinci.", [later], Now.AddHours(1)));

        Assert.Equal((DomainErrorKind.Conflict, "suspension.already_active"), (error.Kind, error.Code));
        Assert.Equal((Now, (DateTimeOffset?)null), (profile.SuspendedAt!.Value, later.ReviewedAt));
    }

    [Fact]
    public void Suspend_RefusesAReportAboutSomeoneElse_BeforeChangingAnything()
    {
        var profile = Profile();
        var mine = ReportAbout(TestData.Emre, Mert);
        var other = ReportAbout(TestData.Emre, TestData.Organizer);

        Assert.Throws<ArgumentException>(() => SuspensionPolicy.Suspend(profile, Admin, "x", [other, mine], Now));
        Assert.Equal((false, (DateTimeOffset?)null), (profile.IsSuspended, mine.ReviewedAt));
    }

    [Fact]
    public void Lift_RestoresTheProfile_AndClosesTheRecord()
    {
        var profile = Profile();
        var suspension = SuspensionPolicy.Suspend(profile, Admin, "x", [], Now);
        var other = Guid.NewGuid();

        SuspensionPolicy.Lift(profile, suspension, other, Now.AddDays(3));

        Assert.Equal((true, (DateTimeOffset?)null), (profile.IsActive, profile.SuspendedAt));
        Assert.Equal((Now.AddDays(3), (Guid?)other, false), (suspension.LiftedAt!.Value, suspension.LiftedById, suspension.IsActive));
    }

    [Fact]
    public void Lift_WhenNotSuspended_Is409()
    {
        var profile = Profile();
        var suspension = SuspensionPolicy.Suspend(profile, Admin, "x", [], Now);
        SuspensionPolicy.Lift(profile, suspension, Admin, Now.AddDays(1));

        Assert.Equal("suspension.not_active", Fails(() => SuspensionPolicy.Lift(profile, suspension, Admin, Now.AddDays(2))).Code);
        Assert.Equal("suspension.not_active", Fails(() => SuspensionPolicy.Lift(Profile(), null, Admin, Now)).Code);
        Assert.Equal(Now.AddDays(1), suspension.LiftedAt);
    }

    [Fact]
    public void Lift_RefusesAnotherPlayersRecord()
    {
        var mert = Profile();
        SuspensionPolicy.Suspend(mert, Admin, "x", [], Now);
        var emresRecord = SuspensionPolicy.Suspend(Profile(TestData.Emre), Admin, "y", [], Now);

        Assert.Throws<ArgumentException>(() => SuspensionPolicy.Lift(mert, emresRecord, Admin, Now));
        Assert.True(mert.IsSuspended);
    }

    [Fact]
    public void ASuspendedProfile_CannotBeChanged_ButCanBeLiftedAndChangedAgain()
    {
        var profile = Profile();
        var suspension = SuspensionPolicy.Suspend(profile, Admin, "x", [], Now);

        Assert.Equal("profile.suspended", Fails(() => profile.Update(Position.Defender, PlayingSide.Any, null, 1)).Code);
        Assert.Equal("profile.suspended", Fails(() => profile.SetProfileVisibility(false)).Code);
        Assert.Equal("profile.suspended", Fails(() => profile.SetMatchRecordVisibility(true)).Code);
        Assert.Equal("profile.suspended",
            Fails(() => profile.SubmitAssessment(Position.Forward, PlayingSide.Any, null, new Dictionary<AssessmentQuestion, int>(), Now)).Code);

        SuspensionPolicy.Lift(profile, suspension, Admin, Now);
        profile.SetProfileVisibility(false);
        Assert.False(profile.ShowProfileToFriends);
    }
}
