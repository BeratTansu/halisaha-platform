using Halisaha.Application.Commands.Me;
using Halisaha.Application.Queries.Me;

namespace Halisaha.Api.Contracts.Me;

/// <summary><c>POST /api/me/deletion</c> gövdesi (Dilim 17): <c>{ password }</c>; parolasız (Google) hesapta <c>{ email }</c> (Dilim 37).</summary>
public sealed record DeleteAccountRequest(string? Password, string? Email = null)
{
    public DeleteAccountCommand ToCommand(Guid actorId) => new(actorId, Password ?? string.Empty, Email);

    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Password = ***, Email = ***");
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
/// kapanacak istekler, Karar 42: takımın başka bir yöneticisine geçecek maçlar ve kaptanlıklar) ve adsız kalacak geçmiş. İstemci hesaplamaz, bunu gösterir.
/// </summary>
public sealed record DeletionPreviewResponse(
    IReadOnlyList<DeletionMatchResponse> CancelledMatches,
    IReadOnlyList<DeletionMatchResponse> LeftMatches,
    int WithdrawnApplications,
    int DeclinedInvitations,
    int PlayedMatches,
    IReadOnlyList<DeletionMatchResponse> HandedOverMatches,
    IReadOnlyList<string> CaptainOf)
{
    public static DeletionPreviewResponse From(DeletionPreview preview) => new(
        [.. preview.Organized.Select(DeletionMatchResponse.From)],
        [.. preview.Joined.Select(DeletionMatchResponse.From)],
        preview.PendingApplications,
        preview.PendingInvitations,
        preview.PlayedMatches,
        [.. preview.HandedOver.Select(DeletionMatchResponse.From)],
        preview.CaptainOf);
}
