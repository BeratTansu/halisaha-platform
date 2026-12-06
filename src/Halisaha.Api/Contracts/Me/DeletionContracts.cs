using Halisaha.Application.Commands.Me;
using Halisaha.Application.Queries.Me;

namespace Halisaha.Api.Contracts.Me;

/// <summary><c>POST /api/me/deletion</c> gövdesi (Dilim 17): <c>{ password }</c>.</summary>
public sealed record DeleteAccountRequest(string Password)
{
    public DeleteAccountCommand ToCommand(Guid actorId) => new(actorId, Password);

    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Password = ***");
        return true;
    }
}

/// <summary>Önizlemedeki maç: ne zaman, nerede, organizatörün dışında kadroda kaç kişi.</summary>
public sealed record DeletionMatchResponse(Guid MatchId, DateTimeOffset StartsAt, string VenueName, int OthersOnRoster)
{
    public static DeletionMatchResponse From(DeletionMatch match) =>
        new(match.MatchId, match.StartsAt, match.VenueName, match.OthersOnRoster);
}

/// <summary>
/// <c>GET /api/me/deletion-preview</c> (Dilim 17, 17-2 B): silinirse hemen olacaklar (iptal edilecek maçlar, boşalacak yerler,
/// kapanacak istekler) ve adsız kalacak geçmiş. İstemci hesaplamaz, bunu gösterir.
/// </summary>
public sealed record DeletionPreviewResponse(
    IReadOnlyList<DeletionMatchResponse> CancelledMatches,
    IReadOnlyList<DeletionMatchResponse> LeftMatches,
    int WithdrawnApplications,
    int DeclinedInvitations,
    int PlayedMatches)
{
    public static DeletionPreviewResponse From(DeletionPreview preview) => new(
        [.. preview.Organized.Select(DeletionMatchResponse.From)],
        [.. preview.Joined.Select(DeletionMatchResponse.From)],
        preview.PendingApplications,
        preview.PendingInvitations,
        preview.PlayedMatches);
}
