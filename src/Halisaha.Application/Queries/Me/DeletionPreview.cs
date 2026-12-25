using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;

namespace Halisaha.Application.Queries.Me;

/// <summary>Önizlemedeki bir maç. <paramref name="OthersOnRoster"/>: organizatörün dışında kadrodaki üye sayısı.</summary>
public sealed record DeletionMatch(Guid MatchId, DateTimeOffset StartsAt, string VenueName, int OthersOnRoster);

/// <summary>Bekleyen bir istek: başvuru (geri çekilir) ya da davet (reddedilir).</summary>
public sealed record DeletionRequest(Guid RequestId, Guid MatchId, bool IsApplication);

/// <summary>
/// Hesap silinirse (Dilim 17): iptal olacak maçlar, boşalacak yerler, kapanacak istekler ve adsız kalacak geçmiş.
/// <see cref="MatchIdsToLock"/> silme komutunun kilitleyeceği maçlar: üç listenin birleşimi.
/// </summary>
public sealed record DeletionPreview(
    IReadOnlyList<DeletionMatch> Organized,
    IReadOnlyList<DeletionMatch> Joined,
    IReadOnlyList<DeletionRequest> PendingRequests,
    int PlayedMatches)
{
    /// <summary>Karar 42: organizatörü olduğu takım maçları; iptal olmaz, takımın başka bir yöneticisine geçer.</summary>
    public IReadOnlyList<DeletionMatch> HandedOver { get; init; } = [];

    /// <summary>Başkasına geçecek kaptanlıklar: takımların adları.</summary>
    public IReadOnlyList<string> CaptainOf { get; init; } = [];

    public int PendingApplications => PendingRequests.Count(r => r.IsApplication);

    public int PendingInvitations => PendingRequests.Count(r => !r.IsApplication);

    public IReadOnlyList<Guid> MatchIdsToLock =>
        [.. Organized.Select(m => m.MatchId).Concat(Joined.Select(m => m.MatchId)).Concat(HandedOver.Select(m => m.MatchId)).Concat(PendingRequests.Select(r => r.MatchId)).Distinct().Order()];
}

public sealed record GetDeletionPreviewQuery(Guid ActorId);

/// <summary>
/// <c>GET /api/me/deletion-preview</c>. 403 <c>profile.required</c>: oyuncu profili yok (admin) ya da hesap zaten silindi;
/// silinecek bir oyuncu hesabı yok.
/// </summary>
public sealed class GetDeletionPreviewHandler(IUserQueries users, IAccountDeletionQueries deletions, TimeProvider timeProvider)
{
    public async Task<DeletionPreview> HandleAsync(GetDeletionPreviewQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        if (!await users.HasPlayerProfileAsync(query.ActorId, cancellationToken))
        {
            throw ProfileErrors.Required();
        }

        return await deletions.GetPreviewAsync(query.ActorId, timeProvider.GetUtcNow(), cancellationToken);
    }
}
