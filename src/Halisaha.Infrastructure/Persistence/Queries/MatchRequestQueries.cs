using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Requests;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>İstek sorguları: projeksiyon, change tracker'a bir şey girmez.</summary>
internal sealed class MatchRequestQueries(HalisahaDbContext context) : IMatchRequestQueries
{
    public Task<Guid?> GetOrganizerIdAsync(Guid matchId, CancellationToken cancellationToken) =>
        context.Matches
            .Where(m => m.Id == matchId)
            .Select(m => (Guid?)m.OrganizerUserId) // nullable projeksiyon: maç yoksa Guid.Empty değil null
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PendingApplicationResult>> ListPendingApplicationsAsync(
        Guid matchId, CancellationToken cancellationToken) =>
        await (from request in context.MatchRequests
               where request.MatchId == matchId
                     && request.Status == RequestStatus.Pending // başvurular ve davetler (Dilim 10)
               join player in context.Users on request.PlayerId equals player.Id
               join profile in context.PlayerProfiles on request.PlayerId equals profile.UserId
               orderby request.CreatedAt, request.Id // ilk gelen üstte; aynı anda gelenler her seferinde aynı sırada
               select new PendingApplicationResult(
                   request.Id,
                   request.Type,
                   request.PlayerId,
                   // G1: herkes "Ad S." görür, organizatör de. Soyadın ilk harfi SQL'de kesilir.
                   player.FirstName + " " + player.LastName.Substring(0, 1) + ".",
                   profile.PreferredPosition,
                   profile.SkillLevel,
                   request.CreatedAt,
                   null))
            .ToListAsync(cancellationToken);
}
