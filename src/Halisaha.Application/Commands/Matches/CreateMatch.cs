using System.Text;
using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Commands.Matches;

/// <summary>
/// Oyuncu yeni bir maç açar; organizatör <see cref="ActorId"/>'dir, token'dan gelir (L2b), gövdeden asla.
/// Zorunlu değerler nullable: eksik alan varsayılan değere (0, ilk enum) dönmesin, doğrulama 400 versin.
/// </summary>
public sealed record CreateMatchCommand(
    Guid ActorId,
    int VenueId,
    MatchType? Type,
    DateTimeOffset? StartsAt,
    int? TeamSize,
    int ExternalPlayerCount,
    string? Description,
    IReadOnlyList<GuestInput?>? Guests = null,
    int? PricePerPlayer = null,
    bool RepeatsWeekly = false,
    Tempo? Tempo = null,
    Guid? SquadId = null,
    bool SeekOpponent = false)
{
    /// <summary>Dilim 17: +1'ler listeyle (sayı yerine). Liste yoksa <see cref="ExternalPlayerCount"/> kadar adsız +1.</summary>
    public IReadOnlyList<GuestEntry> GuestEntries => [.. (Guests ?? []).Select(g => g!.ToEntry())];

    // Açıklama serbest metin; kişisel veri içerebilir (envanter). ToString'de görünmez.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, VenueId = {VenueId}, Type = {Type}, StartsAt = {StartsAt:O}, ");
        builder.Append($"TeamSize = {TeamSize}, ExternalPlayerCount = {ExternalPlayerCount}, Description = ***");
        return true;
    }
}

/// <summary>
/// Yalnızca isteğin şekli. Tarih penceresi, kapasite ve karma maçın çift sayısı domain'in kuralı (Match.Create);
/// açıklama uzunluğu burada yalnızca erken hata için, asıl kapı domain (aynı sabit).
/// </summary>
public sealed class CreateMatchCommandValidator : AbstractValidator<CreateMatchCommand>
{
    public CreateMatchCommandValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(c => c.Type).NotNull().IsInEnum();
        RuleFor(c => c.StartsAt).NotNull();
        RuleFor(c => c.TeamSize).NotNull();
        RuleFor(c => c.Description).MaximumLength(MatchRules.MaxDescriptionLength);

        // Dilim 17: +1 listesi. Sayı da geldiyse ikisi aynı olmalı (eski ve yeni istemci aynı gövdede çelişmesin).
        this.ForGuests(c => c.Guests);
        RuleFor(c => c.ExternalPlayerCount)
            .Must((c, count) => count == 0 || c.Guests is null || count == c.Guests.Count)
            .WithMessage("externalPlayerCount must match the number of guests.");
    }
}

public sealed class CreateMatchHandler(
    IValidator<CreateMatchCommand> validator,
    IUserQueries users,
    IVenueQueries venues,
    IMatchRepository matches,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ISquadRepository squads)
{
    /// <returns>Yeni maçın Id'si (domain üretir).</returns>
    public async Task<Guid> HandleAsync(CreateMatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        // Hata önceliği Karar 8'deki tek kural: Şekil (400) → Kim (403) → Ne (400/409).
        // 1. Şekil.
        await validator.ValidateAndThrowAsync(command, cancellationToken);

        // 2. Kim: yalnızca oyuncu. Transaction dışında: yalnızca okur.
        if (!await users.HasPlayerProfileAsync(command.ActorId, cancellationToken))
        {
            throw MatchCreationErrors.PlayerProfileRequired();
        }

        if (await users.NeedsPositionAsync(command.ActorId, cancellationToken))
        {
            throw ProfileErrors.PositionRequired();
        }

        // 3. Saha var mı, aktif mi. Transaction dışında okunur: kontrol ile kayıt arasında admin sahayı pasife
        //    alırsa maç yine açılır (kabul edilen risk: tek admin, nadir; eski maçlar da pasif sahada durabiliyor).
        var venue = await venues.GetAsync(command.VenueId, cancellationToken) ?? throw MatchCreationErrors.VenueNotFound();
        if (!venue.IsActive)
        {
            throw MatchCreationErrors.VenueInactive();
        }

        // 4. Domain kuralları (başlangıç ileride ve en fazla 30 gün, kapasite, karma maçta çift, açıklama) ve
        //    organizatörün otomatik kadroya eklenmesi. "now" tek kaynaktan (Karar 7).
        var capacity = MatchSizes.CapacityOf(command.Type!.Value, command.TeamSize!.Value);
        var match = command.Guests is null
            ? Match.Create(
                command.ActorId,
                command.VenueId,
                command.Type!.Value,
                command.StartsAt!.Value,
                // "Kaça kaç?" → kapasite (Dilim 16): karmada iki takım, rakiplide yalnızca bizimki platformdan dolar.
                capacity,
                command.ExternalPlayerCount,
                command.Description,
                timeProvider.GetUtcNow(),
                command.PricePerPlayer,
                command.Tempo)
            : Match.Create(
                command.ActorId,
                command.VenueId,
                command.Type!.Value,
                command.StartsAt!.Value,
                capacity,
                command.GuestEntries,
                command.Description,
                timeProvider.GetUtcNow(),
                command.PricePerPlayer,
                command.Tempo);

        if (command.RepeatsWeekly)
        {
            match.SetRepeatsWeekly(command.ActorId, repeats: true, timeProvider.GetUtcNow());
        }

        // 5. Kayıt. Yeni maçı henüz kimse göremediği için kilit gerekmez (Karar 10'daki kilit, var olan maçı
        //    değiştiren komutlar için).
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (command.SquadId is { } squadId)
            {
                await OpenForSquadAsync(match, squadId, ct);
            }

            // Karar 42-4: sahası hazır maç "Rakip bul"a da çıkar. Takımsız ya da karma maçta 409 match.cannot_seek_opponent.
            if (command.SeekOpponent)
            {
                match.SeekOpponent(seek: true, timeProvider.GetUtcNow());
            }

            matches.Add(match);
        }, cancellationToken);

        return match.Id;
    }

    /// <summary>
    /// Karar 42: takım maçı. Takım kilitlenir: aynı anda açılan iki maç "arada 2 saat" kuralını birlikte aşamaz. 404 <c>squad.not_found</c> (üye
    /// değil), 403 <c>squad.not_manager</c>, 409 <c>squad.match_too_close</c>.
    /// </summary>
    private async Task OpenForSquadAsync(Match match, Guid squadId, CancellationToken cancellationToken)
    {
        await squads.LockAsync([squadId], cancellationToken);
        var squad = await squads.GetAsync(squadId, cancellationToken) ?? throw Domain.Errors.SquadErrors.NotFound();
        squad.EnsureManager(match.OrganizerUserId);
        if (await squads.HasMatchNearAsync(squadId, match.StartsAt, SquadRosters.MinGap, exceptMatchId: null, cancellationToken))
        {
            throw Domain.Errors.SquadErrors.MatchTooClose();
        }

        SquadRosters.Open(match, squad, [.. await squads.ListActiveMembersAsync(squadId, cancellationToken)], timeProvider.GetUtcNow());
    }
}
