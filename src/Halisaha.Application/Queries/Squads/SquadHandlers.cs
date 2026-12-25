using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Abstractions.Squads;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Application.Queries.Squads;

/// <summary>Takım sekmesi: takımlarım ve bana gelen açık davetler.</summary>
public sealed record MySquadsResult(IReadOnlyList<MySquadResult> Squads, IReadOnlyList<MySquadInvitationResult> Invitations);

public sealed record ListMySquadsQuery(Guid ActorId);

public sealed class ListMySquadsHandler(ISquadQueries squads, TimeProvider timeProvider)
{
    public async Task<MySquadsResult> HandleAsync(ListMySquadsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var now = timeProvider.GetUtcNow();
        return new MySquadsResult(
            await squads.ListMineAsync(query.ActorId, now, cancellationToken),
            await squads.ListMyInvitationsAsync(query.ActorId, now, cancellationToken));
    }
}

public sealed record GetSquadQuery(Guid ActorId, Guid SquadId);

/// <summary>Takım sayfası. Üye olmayana 404 <c>squad.not_found</c>: takımın var olup olmadığı da söylenmez.</summary>
public sealed class GetSquadHandler(ISquadQueries squads, TimeProvider timeProvider)
{
    public async Task<SquadDetailResult> HandleAsync(GetSquadQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await squads.GetAsync(query.SquadId, query.ActorId, timeProvider.GetUtcNow(), cancellationToken) ?? throw SquadErrors.NotFound();
    }
}

public sealed record GetSquadLinkQuery(Guid ActorId, Guid SquadId);

/// <summary>Etkin bağlantı, yalnızca yöneticilere; yoksa <c>null</c>.</summary>
public sealed class GetSquadLinkHandler(ISquadQueries squads, ISquadLinkTokens tokens, TimeProvider timeProvider)
{
    public async Task<SquadLinkResult?> HandleAsync(GetSquadLinkQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var role = await squads.GetRoleAsync(query.SquadId, query.ActorId, cancellationToken) ?? throw SquadErrors.NotFound();
        if (role == SquadRole.Player)
        {
            throw SquadErrors.NotManager();
        }

        return await squads.GetActiveLinkAsync(query.SquadId, timeProvider.GetUtcNow(), cancellationToken) is { } link
            ? new SquadLinkResult(tokens.Issue(link.Id), link.ExpiresAt, link.JoinedCount)
            : null;
    }
}

/// <param name="ViewerId">Giriş yapmış biri açtıysa; anonimse <c>null</c>.</param>
public sealed record PreviewSquadLinkQuery(string? Token, Guid? ViewerId);

/// <summary>Girişsiz önizleme. Bozuk, süresi dolmuş, iptal, kapanmış takım ve engel aynı 404'ü verir: neden olmadığı söylenmez.</summary>
public sealed class PreviewSquadLinkHandler(ISquadQueries squads, ISquadLinkTokens tokens, TimeProvider timeProvider)
{
    public async Task<SquadLinkPreviewResult> HandleAsync(PreviewSquadLinkQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!tokens.TryRead(query.Token, out var linkId)
            || await squads.GetLinkAsync(linkId, query.ViewerId, timeProvider.GetUtcNow(), cancellationToken) is not { IsUsable: true } link
            || (link.ViewerIsBlocked && !link.ViewerIsMember))
        {
            throw SquadErrors.LinkInvalid();
        }

        return new SquadLinkPreviewResult(
            link.SquadId, link.Name, link.Color, link.DistrictName, link.Tempo, link.MemberCount, link.CaptainName, link.ExpiresAt, link.ViewerIsMember);
    }
}

public sealed record GetSquadRosterQuery(Guid ActorId, Guid MatchId);

/// <summary>Kadro seçme ekranı: kim "varım" dedi. Yalnızca yöneticiler (403 <c>squad.not_manager</c>); takım maçı değilse 404.</summary>
public sealed class GetSquadRosterHandler(ISquadQueries squads, TimeProvider timeProvider)
{
    public async Task<SquadRosterResult> HandleAsync(GetSquadRosterQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var roster = await squads.GetRosterAsync(query.MatchId, timeProvider.GetUtcNow(), cancellationToken) ?? throw Errors.MatchQueryErrors.NotFound();
        return await squads.GetRoleAsync(roster.Squad.Id, query.ActorId, cancellationToken) is SquadRole.Captain or SquadRole.Deputy
            ? roster
            : throw SquadErrors.NotManager();
    }
}

public sealed class ListReportedSquadsHandler(ISquadQueries squads, TimeProvider timeProvider)
{
    /// <summary>Yalnızca site yöneticisi (yetki uçta): açık bildirimi olan takımlar, en eskisi üstte.</summary>
    public Task<IReadOnlyList<ReportedSquadResult>> HandleAsync(CancellationToken cancellationToken) =>
        squads.ListReportedAsync(timeProvider.GetUtcNow(), cancellationToken);
}
