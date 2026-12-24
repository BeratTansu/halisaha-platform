using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Requests;

/// <summary>
/// Organizatör bir oyuncuyu davet eder (Dilim 10). İki yol, biri ve yalnızca biri: <c>PlayerId</c> (birlikte oynadıklarım
/// listesinden, karar 1A) ya da <c>PlayerCode</c> (oyuncunun verdiği kod: kodunu veren davet edilmeyi kabul etmiştir).
/// </summary>
/// <remarks><c>Source</c> (Dilim 20): davetin nereden gönderildiği, yalnızca ölçüm için; verilmezse bilinmiyor.</remarks>
public sealed record InviteToMatchCommand(
    Guid ActorId, Guid MatchId, Guid? PlayerId, string? PlayerCode, Halisaha.Domain.Enums.RequestSource? Source = null);

public sealed class InviteToMatchCommandValidator : AbstractValidator<InviteToMatchCommand>
{
    public InviteToMatchCommandValidator()
    {
        RuleFor(c => c)
            .Must(c => c.PlayerId.HasValue != !string.IsNullOrWhiteSpace(c.PlayerCode))
            .WithName("player")
            .WithMessage("Give either playerId or playerCode, not both.");

        RuleFor(c => c.PlayerId).NotEqual(Guid.Empty).When(c => c.PlayerId.HasValue);

        // Dilim 35: Weekly'yi yalnızca uygulama yazar; istemciden gelseydi davet yer tutar ve kabulü bildirilmezdi.
        RuleFor(c => c.Source).IsInEnum().NotEqual(Halisaha.Domain.Enums.RequestSource.Weekly).When(c => c.Source.HasValue);

        // Dilim 28 (B6): havuz daveti Id iledir. Kod zaten daveti açar; "havuzdan" demek yalnızca kaynağın ölçümünü bozardı.
        RuleFor(c => c.Source)
            .NotEqual(Halisaha.Domain.Enums.RequestSource.Pool)
            .When(c => !string.IsNullOrWhiteSpace(c.PlayerCode))
            .WithMessage("A pool invitation needs playerId, not playerCode.");
    }
}

/// <summary>
/// Sıra: şekil (400) → davet edilecek kişi, kilitten önce (kod: 400 biçim, 404 yok; Id: birlikte oynamadıysan ve arkadaşın
/// değilse 403 <c>invitation.not_teammate</c>) → transaction: oyuncunun profil kilidi (artık etkin değilse 404) → havuz
/// davetiyse havuz denetimi → aranızda engel varsa 409 <c>invitation.unavailable</c> → maç kilidi (404) → çiftin geçmişi ve
/// bekleyen davet sayısı → RequestPolicy.Invite (403 organizatör değil; 409 maç açık değil/başlamış, zaten kadroda,
/// bekleyen istek, daha önce reddedildi, davet sınırı) → ekle. Var olmayan bir Id de 403 alır: Id tahmin eden biri
/// "bu kişi var mı" öğrenemez. Dilim 27: <c>source=Pool</c> ile tanımadığı biri de davet edilebilir, yalnızca bu maçın havuzunda
/// görünüyorsa (değilse 404, 24 saat sınırı 409; <see cref="EnsureInvitableFromPoolAsync"/>). Dilim 28: kilit sırası her yerdeki
/// gibi önce profil, sonra maç. Aynı oyuncuya giden davetler ve onun engeli, askısı, hesap silmesi sırayla çalışır; davet
/// bunlardan birinin commit edilmemiş hâline bakıp karar vermez.
/// </summary>
public sealed class InviteToMatchHandler(
    IValidator<InviteToMatchCommand> validator,
    IUserQueries users,
    ITeammateQueries teammates,
    IFriendQueries friends,
    ISuggestionQueries suggestions,
    IPoolQueries pool,
    IPlayerProfileRepository profiles,
    IMatchRepository matches,
    IMatchRequestRepository requests,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    /// <returns>Yeni davetin Id'si.</returns>
    public async Task<Guid> HandleAsync(InviteToMatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        await validator.ValidateAndThrowAsync(command, cancellationToken);

        var (playerId, isStranger) = await ResolvePlayerAsync(command, cancellationToken);
        var invitationId = Guid.Empty;

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Kendini davet eden organizatör RequestPolicy'den 409 alır; kendi profilini kilitlemeye gerek yok.
            if (playerId != command.ActorId)
            {
                await EnsureInvitableAsync(command, playerId, isStranger, ct);
            }

            // Önce sıraya gir, sonra bak: maçın kendisi, geçmiş ve davet sayısı maç kilidinden sonra.
            var match = await matches.GetForUpdateAsync(command.MatchId, ct) ?? throw MatchQueryErrors.NotFound();
            var history = await requests.GetPairHistoryAsync(command.MatchId, playerId, ct);
            var pendingInvitations = await requests.CountPendingInvitationsAsync(command.MatchId, ct);

            var invitation = RequestPolicy.Invite(
                match, command.ActorId, playerId, history, pendingInvitations, timeProvider.GetUtcNow(), command.Source);

            requests.Add(invitation);
            invitationId = invitation.Id;
        }, cancellationToken);

        return invitationId;
    }

    /// <summary>
    /// Oyuncunun kendisiyle ilgili her şey, profil kilidinden sonra: etkin mi (arkadaşlık askıda da kalır, D3; askıdaki arkadaş davet
    /// edilemez), tanımadığın biriyse havuzda görünüyor mu, aranızda engel var mı (Dilim 26, B4: iki yönde de kapatır). Havuz
    /// engelden önce: tanımadığın birinin engeli 404'ün içinde kalır, ayrı bir cevapla sızmaz.
    /// </summary>
    private async Task EnsureInvitableAsync(InviteToMatchCommand command, Guid playerId, bool isStranger, CancellationToken cancellationToken)
    {
        if (await profiles.LockAsync(playerId, cancellationToken) != ProfileLockState.Active)
        {
            throw PlayerErrors.NotFound();
        }

        if (isStranger)
        {
            await EnsureInvitableFromPoolAsync(command, playerId, cancellationToken);
        }

        if (await friends.IsBlockedAsync(command.ActorId, playerId, cancellationToken))
        {
            throw InvitationErrors.Unavailable();
        }
    }

    /// <returns>Davet edilecek kişi ve onu Id'siyle, tanımadan mı davet ettiği (yalnızca havuzdan olabilir).</returns>
    private async Task<(Guid PlayerId, bool IsStranger)> ResolvePlayerAsync(InviteToMatchCommand command, CancellationToken cancellationToken)
    {
        if (command.PlayerId is { } playerId)
        {
            var isStranger = playerId != command.ActorId
                && !await teammates.PlayedTogetherAsync(command.ActorId, playerId, cancellationToken)
                && !await friends.AreFriendsAsync(command.ActorId, playerId, cancellationToken);
            if (isStranger && command.Source != Halisaha.Domain.Enums.RequestSource.Pool)
            {
                throw InvitationErrors.NotTeammate();
            }

            return (playerId, isStranger);
        }

        if (!PlayerCodes.TryNormalize(command.PlayerCode, out var code))
        {
            throw PlayerErrors.InvalidCode();
        }

        var player = await users.FindPlayerByCodeAsync(code, cancellationToken) ?? throw PlayerErrors.NotFound();
        return (player.PlayerId, IsStranger: false);
    }

    /// <summary>
    /// Dilim 27: tanımadığı birini "Müsait" sekmesinden davet. Oyuncu bu maçın havuzunda görünmüyorsa (artık müsait değil, zamanı,
    /// ilçesi ya da pozisyonu tutmuyor, meşgul, engel, yalnızca tanıdıklarına açık, 7 günlük ret penceresi) 404 <c>player.not_found</c>:
    /// neden görünmediği sızmaz. Görünüyor ama bu organizatör son 24 saatte ona havuz daveti gönderdiyse 409 <c>invitation.pool_limit</c>.
    /// Maçla ilişkisi (kadroda, bekleyen istek, ret) burada sorulmaz: RequestPolicy'nin 409'ları maç kilidinden sonra. Dilim 28:
    /// profil kilidi altında, aynı organizatörün iki maçından eşzamanlı iki davetten ikincisi birincisini görür (409).
    /// </summary>
    private async Task EnsureInvitableFromPoolAsync(InviteToMatchCommand command, Guid playerId, CancellationToken cancellationToken)
    {
        var row = await suggestions.GetMatchAsync(command.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        var facts = await pool.GetAsync(
            row.ProvinceId, timeProvider.GetUtcNow(), Queries.Suggestions.PoolGraph.MaxMatches, playerId, cancellationToken);
        var match = facts.Matches.FirstOrDefault(m => m.Match.Id == command.MatchId);
        var player = facts.Players.FirstOrDefault(p => p.PlayerId == playerId);
        if (match is null || player is null || match.OrganizerId != command.ActorId)
        {
            throw PlayerErrors.NotFound();
        }

        var gaps = LineGaps.Of(row.Type, row.Capacity, row.FormationA, row.FormationB, row.RosterLines);
        var pair = Queries.Suggestions.PoolGraph.PairOf(facts, match, player, gaps) with { Related = false };
        if (!PoolRules.IsEdge(pair with { PoolInvitedLast24Hours = false }))
        {
            throw PlayerErrors.NotFound();
        }

        if (pair.PoolInvitedLast24Hours)
        {
            throw InvitationErrors.PoolLimit();
        }
    }
}
