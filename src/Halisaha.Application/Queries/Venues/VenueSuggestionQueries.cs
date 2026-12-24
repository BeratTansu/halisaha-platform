using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Queries.Venues;

/// <summary>
/// Bir saha önerisi. <see cref="SuggestedById"/> ve <see cref="SuggestedByName"/> (tam ad) yalnızca yönetici cevabına girer; öneren hesabını
/// sildiyse boş.
/// </summary>
public sealed record VenueSuggestionResult(
    Guid Id, string Name, LocationSummary District, LocationSummary Province, string? Note, VenueSuggestionStatus Status,
    DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, int? VenueId, Guid? SuggestedById, string? SuggestedByName);

public sealed record ListMyVenueSuggestionsQuery(Guid ActorId);

public sealed class ListMyVenueSuggestionsHandler(IVenueSuggestionStore suggestions)
{
    public const int MaxListed = 20;

    public Task<IReadOnlyList<VenueSuggestionResult>> HandleAsync(ListMyVenueSuggestionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return suggestions.ListOfAsync(query.ActorId, MaxListed, cancellationToken);
    }
}

public sealed record ListVenueSuggestionsQuery(bool PendingOnly);

public sealed class ListVenueSuggestionsHandler(IVenueSuggestionStore suggestions)
{
    public const int MaxListed = 200;

    public Task<IReadOnlyList<VenueSuggestionResult>> HandleAsync(ListVenueSuggestionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return suggestions.ListAsync(query.PendingOnly, MaxListed, cancellationToken);
    }
}

public sealed record GetVenueSuggestionQuery(Guid SuggestionId);

public sealed class GetVenueSuggestionHandler(IVenueSuggestionStore suggestions)
{
    public async Task<VenueSuggestionResult> HandleAsync(GetVenueSuggestionQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await suggestions.GetAsync(query.SuggestionId, cancellationToken) ?? throw VenueSuggestionErrors.NotFound();
    }
}
