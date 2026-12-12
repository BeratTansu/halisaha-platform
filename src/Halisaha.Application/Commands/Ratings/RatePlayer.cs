using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Ratings;

/// <summary>
/// Puanlayan (token'dan) bir oyuncuya bu maç için puan verir. Değerler nullable: eksik alan sessizce 0 ya da boş Guid
/// olmasın, 400 olsun. Dilim 22: <paramref name="Attributes"/> oyuncunun bu maçtaki özellikleri (yoksa boş liste sayılır).
/// </summary>
public sealed record RatePlayerCommand(
    Guid ActorId, Guid MatchId, Guid? RateeId, int? Score, IReadOnlyList<AttributeRatingEntry?>? Attributes = null);

/// <summary>Bir özellik (Dilim 22): değer zorunlu; "değiştirildi mi" gelmezse hayır.</summary>
public sealed record AttributeRatingEntry(PlayerAttribute? Attribute, int? Value, bool? Changed);

/// <summary>Şekil: iki alan da var. Puanın 1–5 aralığı ve kendine puan domain'de (RatingPolicy), tek yerde.</summary>
public sealed class RatePlayerCommandValidator : AbstractValidator<RatePlayerCommand>
{
    public RatePlayerCommandValidator()
    {
        RuleFor(c => c.RateeId).NotNull();
        RuleFor(c => c.Score).NotNull();
        RuleForEach(c => c.Attributes)
            .Must(a => a is { Attribute: not null, Value: not null })
            .WithMessage("Each attribute needs an attribute and a value.");
    }
}

/// <summary>
/// Sıra (Karar 10, kilit tablosu): maç + kadro KİLİTSİZ → puanlayanın bu maçtaki geçmişi → RatingPolicy.Rate → ekle.
/// Kilit yok, çünkü puan sınırlı ve paylaşılan bir şey için yarışmaz (kapasite gibi). Çift tıklamada iki istek de
/// boş geçmiş görebilir: ikinci kaydı (MatchId, RaterId, RateeId) unique index reddeder → 409 <c>rating.already_rated</c>.
/// 400 şekil, puan aralığı, kendine puan, özellik seti (<c>rating.invalid_attributes</c>); 403 kadroda değil; 404 maç yok;
/// 409 tamamlanmamış, 7 gün geçmiş, iki taraftan biri "geldi" değil, başka takımdan (<c>rating.not_teammate</c>), zaten
/// puan verilmiş.
/// </summary>
public sealed class RatePlayerHandler(
    IValidator<RatePlayerCommand> validator,
    IMatchRepository matches,
    IRatingRepository ratings,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    /// <returns>Yeni puanın Id'si.</returns>
    public async Task<Guid> HandleAsync(RatePlayerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        await validator.ValidateAndThrowAsync(command, cancellationToken);

        var ratingId = Guid.Empty;

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var match = await matches.GetWithRosterAsync(command.MatchId, ct) ?? throw MatchQueryErrors.NotFound();
            var history = await ratings.GetRaterHistoryAsync(command.MatchId, command.ActorId, ct);

            var attributes = (command.Attributes ?? [])
                .Select(a => new AttributeRatingInput(a!.Attribute!.Value, a.Value!.Value, a.Changed ?? false))
                .ToList();
            var rating = RatingPolicy.Rate(
                match, command.ActorId, command.RateeId!.Value, command.Score!.Value, attributes, history, timeProvider.GetUtcNow());

            ratings.Add(rating);
            ratingId = rating.Id;
        }, cancellationToken);

        return ratingId;
    }
}
