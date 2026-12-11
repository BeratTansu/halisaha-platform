using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Matches;

/// <summary>Bir oyuncunun yeri (Dilim 16). Değerler nullable: eksik alan sessizce A takımı ya da kaleci olmasın, 400 olsun.</summary>
public sealed record LineupPlacementEntry(Guid PlayerId, Team? Team, Position? Line, int? Order);

/// <summary>
/// Organizatör kadro düzenini bütün hâliyle kaydeder (karar V3: taslak + tek "Kaydet"). Dizilişler "3-2-1" metni;
/// rakipli maçta yalnızca A. Düzende olmayan kadro oyuncusunun yerini kural seçer (karar V4).
/// </summary>
/// <summary>Bir +1'in yeri (Dilim 17, "+1" kararı A): oyuncununki gibi; <paramref name="GuestId"/> kadrodaki +1 listesinden.</summary>
public sealed record GuestPlacementEntry(Guid GuestId, Team? Team, Position? Line, int? Order);

public sealed record ArrangeLineupCommand(
    Guid ActorId, Guid MatchId, string? FormationA, string? FormationB, IReadOnlyList<LineupPlacementEntry?>? Placements,
    IReadOnlyList<GuestPlacementEntry?>? GuestPlacements = null);

/// <summary>Şekil (veritabanına gitmeden): liste var (boş olabilir), kapasiteden uzun değil, her satırda oyuncu, takım, hat, sıra.</summary>
public sealed class ArrangeLineupCommandValidator : AbstractValidator<ArrangeLineupCommand>
{
    public ArrangeLineupCommandValidator()
    {
        RuleFor(c => c.Placements).NotNull();

        RuleFor(c => c.Placements!)
            .Must(placements => placements.Count <= MatchRules.MaxCapacity)
            .WithMessage($"At most {MatchRules.MaxCapacity} placements.")
            .When(c => c.Placements is not null);

        RuleForEach(c => c.Placements)
            .Must(p => p is not null && p.PlayerId != Guid.Empty)
            .WithMessage("Each placement needs a player.")
            .Must(p => p is null || (p.Team is { } team && Enum.IsDefined(team)))
            .WithMessage("Team must be A or B.")
            .Must(p => p is null || (p.Line is { } line && Enum.IsDefined(line)))
            .WithMessage("Line must be one of the positions.")
            .Must(p => p is null || p.Order is >= 0)
            .WithMessage("Order must be zero or more.");

        // Dilim 17: +1'lerin yerleri; aynı şekil kuralları.
        RuleFor(c => c.GuestPlacements!)
            .Must(placements => placements.Count <= MatchRules.MaxCapacity)
            .WithMessage($"At most {MatchRules.MaxCapacity} guest placements.")
            .When(c => c.GuestPlacements is not null);

        RuleForEach(c => c.GuestPlacements)
            .Must(p => p is not null && p.GuestId != Guid.Empty)
            .WithMessage("Each guest placement needs a guest.")
            .Must(p => p is null || (p.Team is { } team && Enum.IsDefined(team)))
            .WithMessage("Team must be A or B.")
            .Must(p => p is null || (p.Line is { } line && Enum.IsDefined(line)))
            .WithMessage("Line must be one of the positions.")
            .Must(p => p is null || p.Order is >= 0)
            .WithMessage("Order must be zero or more.");
    }
}

/// <summary>
/// 400 şekil, diziliş metni bozuk ya da domain kuralı (<c>lineup.*</c>); 403 organizatör değil; 404 maç yok; 409 maç açık değil,
/// başlamış ya da düzende kadroda olmayan biri var (<c>lineup.roster_changed</c>: istemci yeniden okur). Hepsi ya da hiçbiri;
/// kilit, aynı anda gelen bir kabulün ya da ayrılmanın kadroyu kontrolden sonra değiştirmesini engeller.
/// </summary>
public sealed class ArrangeLineupHandler(
    IValidator<ArrangeLineupCommand> validator,
    IMatchRepository matches,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task HandleAsync(ArrangeLineupCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var plan = ToPlan(command);

        await LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken,
            match => match.ArrangeLineup(command.ActorId, plan, timeProvider.GetUtcNow()));
    }

    /// <summary>Doğrulanmış komuttan domain'in düzeni (Dilim 22'de oynanan kadronun düzeltmesi de kullanır).</summary>
    internal static LineupPlan ToPlan(ArrangeLineupCommand command) => new(
        ParseOrNull(command.FormationA),
        ParseOrNull(command.FormationB),
        [.. command.Placements!.Select(p => new LineupPlacement(p!.PlayerId, p.Team!.Value, p.Line!.Value, p.Order!.Value))],
        [.. (command.GuestPlacements ?? []).Select(p => new GuestPlacement(p!.GuestId, p.Team!.Value, p.Line!.Value, p.Order!.Value))]);

    private static Formation? ParseOrNull(string? text) =>
        text is null ? null : Formation.TryParse(text, out var formation) ? formation : throw LineupErrors.InvalidFormation();
}

/// <summary>"Otomatiğe dön" (Dilim 16): bütün düzen silinir. 403 organizatör değil; 404 maç yok; 409 açık değil ya da başlamış.</summary>
public sealed record ResetLineupCommand(Guid ActorId, Guid MatchId);

public sealed class ResetLineupHandler(IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(ResetLineupCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        return LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken,
            match => match.ResetLineup(command.ActorId, timeProvider.GetUtcNow()));
    }
}

/// <summary>
/// "Böyle mi oynadınız?" (Dilim 22, N22-1 C). <paramref name="Correction"/> yoksa "evet, böyle oynadık"; varsa düzeltme, kadro
/// düzeninin gövdesiyle aynı şekilde (aynı doğrulayıcı) ve herkesin bir yeri olmalı.
/// </summary>
public sealed record ConfirmPlayedLineupCommand(Guid ActorId, Guid MatchId, ArrangeLineupCommand? Correction);

/// <summary>
/// 400 şekil ya da düzen kuralı (<c>lineup.*</c>, <c>lineup.played_incomplete</c>); 403 organizatör değil; 404 maç yok; 409 maç
/// tamamlanmamış (<c>lineup.played_match_not_completed</c>), yoklama penceresi kapanmış (<c>lineup.played_window_closed</c>),
/// fotoğrafı yok (<c>lineup.played_missing</c>, Dilim 22'den önce tamamlanmış) ya da düzeltmede kadroda olmayan biri var.
/// Kilit, aynı anda gelen bir yoklamayla sıraya girmek için (ikisi de tamamlanmış maçı değiştirir).
/// </summary>
public sealed class ConfirmPlayedLineupHandler(
    IValidator<ArrangeLineupCommand> validator,
    IMatchRepository matches,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task HandleAsync(ConfirmPlayedLineupCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        LineupPlan? correction = null;
        if (command.Correction is { } body)
        {
            await validator.ValidateAndThrowAsync(body, cancellationToken);
            correction = ArrangeLineupHandler.ToPlan(body);
        }

        await LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken,
            match => match.ConfirmPlayedLineup(command.ActorId, correction, timeProvider.GetUtcNow()));
    }
}
