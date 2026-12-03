using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Matches;

/// <summary>Bir oyuncunun yoklaması. <c>Attendance</c> nullable: eksik alan sessizce NotRecorded olmasın, 400 olsun.</summary>
public sealed record AttendanceEntry(Guid PlayerId, Attendance? Attendance);

/// <summary>
/// Organizatör yoklamayı toplu girer (Dilim 9). Listede olmayan oyuncunun kaydı değişmez: ilk girişte NotRecorded
/// kalır (Karar 1A: hatırlamadığın oyuncuyu işaretlemezsin), sonraki düzeltmede eski değerini korur.
/// </summary>
public sealed record RecordAttendanceCommand(Guid ActorId, Guid MatchId, IReadOnlyList<AttendanceEntry>? Entries);

/// <summary>Şekil (veritabanına gitmeden): boş olmayan liste, kapasiteden uzun değil, her oyuncu bir kez, değer Present ya da Absent.</summary>
public sealed class RecordAttendanceCommandValidator : AbstractValidator<RecordAttendanceCommand>
{
    public RecordAttendanceCommandValidator()
    {
        RuleFor(c => c.Entries).NotEmpty();

        RuleFor(c => c.Entries!)
            .Must(entries => entries.Count <= MatchRules.MaxCapacity)
            .WithMessage($"At most {MatchRules.MaxCapacity} entries.")
            .Must(entries => entries.Where(e => e is not null).GroupBy(e => e.PlayerId).All(g => g.Count() == 1))
            .WithMessage("Each player can appear only once.")
            .When(c => c.Entries is { Count: > 0 });

        RuleForEach(c => c.Entries)
            .Must(e => e is not null && e.PlayerId != Guid.Empty)
            .WithMessage("Each entry needs a player.")
            .Must(e => e is null || e.Attendance is Attendance.Present or Attendance.Absent)
            .WithMessage("Attendance must be Present or Absent.");
    }
}

/// <summary>
/// 400 şekil ya da organizatörün kendi satırı (<c>attendance.cannot_record_organizer</c>); 403 organizatör değil;
/// 404 maç yok; 409 maç tamamlanmamış, 48 saatlik pencere kapanmış ya da listedeki biri kadroda değil.
/// Hepsi ya da hiçbiri: bir satır hatalıysa transaction geri alınır, hiçbir kayıt değişmez. Kilit: aynı anda iki
/// sekmeden gelen iki liste sıraya girer; ikincisi birincinin yazdığını görür ve üzerine yazar (son yazan geçerli).
/// </summary>
public sealed class RecordAttendanceHandler(
    IValidator<RecordAttendanceCommand> validator,
    IMatchRepository matches,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task HandleAsync(RecordAttendanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await validator.ValidateAndThrowAsync(command, cancellationToken);

        await LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken, match =>
        {
            var now = timeProvider.GetUtcNow();
            foreach (var entry in command.Entries!)
            {
                match.RecordAttendance(command.ActorId, entry.PlayerId, entry.Attendance!.Value, now);
            }
        });
    }
}
