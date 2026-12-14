using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 26 (A8, B6): bildirme kuralları ve sırası; not temizliği; inceleme bir kez.</summary>
public class ReportPolicyTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly Guid Mert = TestData.Mert;
    private static readonly DateTimeOffset Now = TestData.Now;

    private static DomainException Fails(Action action) => Assert.Throws<DomainException>(action);

    [Fact]
    public void Create_KeepsWhoWhomWhyAndTheCleanedNote()
    {
        var report = ReportPolicy.Create(Ahmet, Mert, ReportReason.NoShow, "  Üç maçtır\ngelmedi.\t ", true, false, 0, Now);

        Assert.Equal((Ahmet, Mert, ReportReason.NoShow, "Üç maçtır gelmedi.", Now, (DateTimeOffset?)null),
            ((Guid)report.ReporterId!, report.ReportedId, report.Reason, report.Note, report.CreatedAt, report.ReviewedAt));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("\n\t", null)]
    [InlineData(" a ", "a")]
    public void CleanNote(string? note, string? expected) => Assert.Equal(expected, ReportPolicy.CleanNote(note));

    [Fact]
    public void Order_Self_Reason_Note_Acquaintance_Open_Daily()
    {
        var tooLong = new string('x', ReportPolicy.MaxNoteLength + 1);

        Assert.Equal("report.self", Fails(() => ReportPolicy.Create(Ahmet, Ahmet, (ReportReason)99, tooLong, false, true, 99, Now)).Code);
        Assert.Equal("report.invalid_reason", Fails(() => ReportPolicy.Create(Ahmet, Mert, (ReportReason)99, tooLong, false, true, 99, Now)).Code);
        Assert.Equal("report.note_too_long", Fails(() => ReportPolicy.Create(Ahmet, Mert, ReportReason.Other, tooLong, false, true, 99, Now)).Code);
        Assert.Equal("report.not_allowed", Fails(() => ReportPolicy.Create(Ahmet, Mert, ReportReason.Other, null, false, true, 99, Now)).Code);
        Assert.Equal("report.already_open", Fails(() => ReportPolicy.Create(Ahmet, Mert, ReportReason.Other, null, true, true, 99, Now)).Code);
        Assert.Equal("report.too_many",
            Fails(() => ReportPolicy.Create(Ahmet, Mert, ReportReason.Other, null, true, false, ReportPolicy.MaxReportsPerDay, Now)).Code);
        Assert.NotNull(ReportPolicy.Create(Ahmet, Mert, ReportReason.Other, new string('x', ReportPolicy.MaxNoteLength), true, false, ReportPolicy.MaxReportsPerDay - 1, Now));
    }

    [Fact]
    public void Review_KeepsTheFirstReviewer()
    {
        var report = ReportPolicy.Create(Ahmet, Mert, ReportReason.FakeAccount, null, true, false, 0, Now);
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());

        report.MarkReviewed(first, Now.AddHours(1));
        report.MarkReviewed(second, Now.AddHours(2));

        Assert.Equal((first, Now.AddHours(1)), (report.ReviewedById!.Value, report.ReviewedAt!.Value));
    }
}
