using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Commands.Me;

/// <summary>
/// <c>PUT /api/me/assessment</c> (Dilim 22, N22-5): profil sorularının hepsi birlikte, hatlarla. Kim olduğu token'dan.
/// Zorunlu alanlar nullable: eksik alan varsayılan değere (ilk enum) dönmesin, doğrulama 400 versin.
/// </summary>
public sealed record SubmitAssessmentCommand(
    Guid ActorId,
    Position? PreferredPosition,
    PlayingSide? Side,
    Position? SecondaryPosition,
    IReadOnlyDictionary<AssessmentQuestion, int>? Answers);

/// <summary>
/// Yalnızca şekil. Hangi soruların gerektiği, cevap aralıkları, ikinci hattın birinciden farklı olması domain'in kuralı
/// (<c>PlayerAssessment.EnsureValid</c>, <c>PlayerProfile.SubmitAssessment</c>): iki yerde yazılan kural bir gün ayrışır.
/// </summary>
public sealed class SubmitAssessmentCommandValidator : AbstractValidator<SubmitAssessmentCommand>
{
    public SubmitAssessmentCommandValidator()
    {
        RuleFor(c => c.PreferredPosition).NotNull();
        RuleFor(c => c.Side).NotNull();
        RuleFor(c => c.Answers).NotNull();
    }
}

/// <summary>
/// 200 + hesabın dökümü (sonuç ekranı ikinci istek atmasın). Sıra: şekil (400) → kim: oyuncu profili (403) → transaction:
/// profil yüklenir, domain doğrular ve seviyeyi hesaplar (400). Kilit yok: profil yalnızca sahibinin değiştirdiği tek satır.
/// Seviye yazan tek kapı domain'de: handler seviye görmez, göndermez.
/// </summary>
public sealed class SubmitAssessmentHandler(
    IValidator<SubmitAssessmentCommand> validator,
    IUserQueries users,
    IPlayerProfileRepository profiles,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<AssessmentResult> HandleAsync(SubmitAssessmentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        await validator.ValidateAndThrowAsync(command, cancellationToken);

        if (!await users.HasPlayerProfileAsync(command.ActorId, cancellationToken))
        {
            throw ProfileErrors.Required();
        }

        AssessmentSnapshot snapshot = null!;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var profile = await profiles.GetAsync(command.ActorId, ct) ?? throw ProfileErrors.Required();
            profile.SubmitAssessment(
                command.PreferredPosition!.Value, command.Side!.Value, command.SecondaryPosition, command.Answers!, timeProvider.GetUtcNow());

            snapshot = new AssessmentSnapshot(
                profile.PreferredPosition,
                profile.Side,
                profile.SecondaryPosition,
                profile.SkillLevel,
                profile.AssessedAt,
                profile.AssessmentAnswers.ToDictionary(a => a.Question, a => a.Answer));
        }, cancellationToken);

        return AssessmentResult.From(snapshot);
    }
}
