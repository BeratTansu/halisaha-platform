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

        RuleFor(c => c.Source).IsInEnum().When(c => c.Source.HasValue);
    }
}

/// <summary>
/// Sıra: şekil (400) → davet edilecek kişi, kilitten önce (kod: 400 biçim, 404 yok; Id: birlikte oynamadıysan ve arkadaşın
/// değilse 403; Dilim 26: aranızda engel varsa 409 <c>invitation.unavailable</c>
/// <c>invitation.not_teammate</c>; ikisi de bu maça ait değişebilir veri değil) → kilit + maç (404) → çiftin geçmişi ve
/// bekleyen davet sayısı → RequestPolicy.Invite (403 organizatör değil; 409 maç açık değil/başlamış, zaten kadroda,
/// bekleyen istek, daha önce reddedildi, davet sınırı) → ekle. Var olmayan bir Id de 403 alır: Id tahmin eden biri
/// "bu kişi var mı" öğrenemez. Dilim 27: <c>source=Pool</c> ile tanımadığı biri de davet edilebilir, yalnızca bu maçın havuzunda
/// görünüyorsa (değilse 404, 24 saat sınırı 409; <see cref="EnsureInvitableFromPoolAsync"/>).
/// </summary>
public sealed class InviteToMatchHandler(
    IValidator<InviteToMatchCommand> validator,
    IUserQueries users,
    ITeammateQueries teammates,
    IFriendQueries friends,
    ISuggestionQueries suggestions,
    IPoolQueries pool,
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

        var playerId = await ResolvePlayerAsync(command, cancellationToken);

        // Dilim 26 (B4): engel iki yönde de daveti kapatır. Kilitten önce: engel bu maçın verisi değil (eşzamanlı engelle yarışan
        // davet kalabilir; davetli yine reddeder, kabul edilen risk).
        if (playerId != command.ActorId && await friends.IsBlockedAsync(command.ActorId, playerId, cancellationToken))
        {
            throw InvitationErrors.Unavailable();
        }

        var invitationId = Guid.Empty;

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Önce sıraya gir, sonra bak: kilit ilk okuma; geçmiş ve davet sayısı kilitten sonra.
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

    private async Task<Guid> ResolvePlayerAsync(InviteToMatchCommand command, CancellationToken cancellationToken)
    {
        if (command.PlayerId is { } playerId)
        {
            if (playerId != command.ActorId
                && !await teammates.PlayedTogetherAsync(command.ActorId, playerId, cancellationToken)
                && !await friends.AreFriendsAsync(command.ActorId, playerId, cancellationToken))
            {
                if (command.Source != Halisaha.Domain.Enums.RequestSource.Pool)
                {
                    throw InvitationErrors.NotTeammate();
                }

                await EnsureInvitableFromPoolAsync(command, playerId, cancellationToken);
            }

            // Parti 2: arkadaşlık askıda da kalır (D3); askıdaki arkadaş Id'siyle davet edilemez (kodla aramada zaten bulunmaz).
            if (playerId != command.ActorId && !await users.HasPlayerProfileAsync(playerId, cancellationToken))
            {
                throw PlayerErrors.NotFound();
            }

            return playerId;
        }

        if (!PlayerCodes.TryNormalize(command.PlayerCode, out var code))
        {
            throw PlayerErrors.InvalidCode();
        }

        var player = await users.FindPlayerByCodeAsync(code, cancellationToken) ?? throw PlayerErrors.NotFound();
        return player.PlayerId;
    }

    /// <summary>
    /// Dilim 27: tanımadığı birini "Müsait" sekmesinden davet. Oyuncu bu maçın havuzunda görünmüyorsa (artık müsait değil, zamanı,
    /// ilçesi ya da pozisyonu tutmuyor, meşgul, engel, yalnızca tanıdıklarına açık, 7 günlük ret penceresi) 404 <c>player.not_found</c>:
    /// neden görünmediği sızmaz. Görünüyor ama bu organizatör son 24 saatte ona havuz daveti gönderdiyse 409 <c>invitation.pool_limit</c>.
    /// Maçla ilişkisi (kadroda, bekleyen istek, ret) burada sorulmaz: RequestPolicy'nin 409'ları kilitten sonra. Kilitten önce: aynı
    /// organizatörün iki maçından eşzamanlı iki havuz daveti ikisi de geçebilir (kabul edilen risk).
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
