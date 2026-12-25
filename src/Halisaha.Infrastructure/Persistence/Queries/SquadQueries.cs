using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Queries.Squads;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <inheritdoc cref="ISquadQueries"/>
internal sealed class SquadQueries(HalisahaDbContext context) : ISquadQueries
{
    /// <summary>Ana sayfadaki her bölümde en çok bu kadar satır; gerisi kendi sayfasında.</summary>
    private const int MaxOnHome = 10;

    public Task<Guid?> GetLinkSquadIdAsync(Guid linkId, CancellationToken cancellationToken) =>
        context.SquadLinks.Where(l => l.Id == linkId).Select(l => (Guid?)l.SquadId).SingleOrDefaultAsync(cancellationToken);

    public Task<Guid?> GetInvitationSquadIdAsync(Guid invitationId, CancellationToken cancellationToken) =>
        context.SquadInvitations.Where(i => i.Id == invitationId).Select(i => (Guid?)i.SquadId).SingleOrDefaultAsync(cancellationToken);

    public async Task<(Guid SquadId, Guid PlayerId)?> GetApplicationEndsAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await context.SquadApplications.Where(a => a.Id == applicationId).Select(a => new { a.SquadId, a.PlayerId })
            .SingleOrDefaultAsync(cancellationToken) is { } row ? (row.SquadId, row.PlayerId) : null;

    public async Task<IReadOnlyList<SeekingSquadResult>> SearchSeekingAsync(
        int districtId, Guid viewerId, DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        var provinceId = await context.Districts.Where(d => d.Id == districtId).Select(d => d.ProvinceId).SingleOrDefaultAsync(cancellationToken);
        var (playedSince, sentAfter, rejectedAfter) =
            (now - SquadApplication.AfterMatch, now - SquadApplication.Lifetime, now - SquadApplication.WaitAfterRejection);

        // Yöneticilerinden biriyle aramda engel olan takım listede yok (başvuru da onlara sorulur); nedeni söylenmez.
        var rows = await (from squad in context.Squads
                          join district in context.Districts on squad.DistrictId equals district.Id
                          where squad.ClosedAt == null
                                && !context.UserBlocks.Any(b =>
                                    (b.BlockerId == viewerId && squad.Members.Any(m => m.Role != SquadRole.Player && m.UserId == b.BlockedId))
                                    || (b.BlockedId == viewerId && squad.Members.Any(m => m.Role != SquadRole.Player && m.UserId == b.BlockerId)))
                          let isMine = squad.Members.Any(m => m.UserId == viewerId)
                          let seeks = squad.WantedUntil != null && squad.WantedUntil > now
                          let played = !isMine && context.Matches.Any(m => m.SquadId == squad.Id && m.Status == MatchStatus.Completed
                              && m.StartsAt >= playedSince
                              && m.Participations.Any(p => p.PlayerId == viewerId && p.Attendance == Attendance.Present))
                          let application = context.SquadApplications
                              .Where(a => a.SquadId == squad.Id && a.PlayerId == viewerId && a.Status == SquadApplicationStatus.Pending && a.CreatedAt > sentAfter)
                              .Select(a => (Guid?)a.Id).FirstOrDefault()
                          where (seeks && district.ProvinceId == provinceId) || application != null || played
                          orderby played descending, squad.DistrictId == districtId descending, squad.WantedUntil descending, squad.Id
                          select new
                          {
                              Badge = new SquadBadge(squad.Id, squad.Name, squad.Color), District = district.Name, Members = squad.Members.Count(),
                              Captain = context.Users.Where(u => squad.Members.Any(m => m.UserId == u.Id && m.Role == SquadRole.Captain))
                                  .Select(u => u.ShortName).FirstOrDefault() ?? "",
                              squad.Tempo, Positions = seeks ? squad.WantedPositions : null, isMine, played, application,
                              Waits = squad.Removals.Any(r => r.UserId == viewerId) || context.SquadApplications.Any(a =>
                                  a.SquadId == squad.Id && a.PlayerId == viewerId && a.Status == SquadApplicationStatus.Rejected
                                  && a.RespondedAt > rejectedAfter),
                          })
            .Take(limit).ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(r => new SeekingSquadResult(
                r.Badge, r.District, r.Members, r.Captain, r.Tempo, PositionSets.Singles(r.Positions ?? PositionSet.None), r.isMine, r.played,
                r.application, !r.isMine && r.application is null && !r.Waits && r.Members < Squad.MaxMembers)),
        ];
    }

    public async Task<SquadApplicationsRow> GetApplicationsAsync(Guid squadId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var squad = await context.Squads.Where(s => s.Id == squadId)
            .Select(s => new { Badge = new SquadBadge(s.Id, s.Name, s.Color), s.WantedPositions, s.WantedUntil, Members = s.Members.Count() })
            .SingleAsync(cancellationToken);
        var (playedSince, sentAfter, invitedAfter) =
            (now - SquadApplication.AfterMatch, now - SquadApplication.Lifetime, now - SquadInvitation.Lifetime);
        var managers = context.Squads.Where(s => s.Id == squadId).SelectMany(s => s.Members).Where(m => m.Role != SquadRole.Player).Select(m => m.UserId);
        var played = from match in context.Matches
                     where match.SquadId == squadId && match.Status == MatchStatus.Completed
                     from p in match.Participations
                     where p.Attendance == Attendance.Present
                     select new { p.PlayerId, match.StartsAt };

        // Hesabı etkin olan ve yöneticilerden hiçbiriyle engeli olmayanlar.
        var people = from profile in context.ActivePlayerProfiles
                     join user in context.Users on profile.UserId equals user.Id
                     where !context.UserBlocks.Any(b => (b.BlockerId == profile.UserId && managers.Contains(b.BlockedId))
                         || (b.BlockedId == profile.UserId && managers.Contains(b.BlockerId)))
                     select new
                     {
                         profile.UserId, user.ShortName, profile.PreferredPosition, profile.SkillLevel, profile.ShowProfileToFriends,
                         Jersey = profile.JerseyColor != null && profile.JerseyNumber != null
                             ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                             : null,
                     };

        var applications = await (from application in context.SquadApplications
                                  join person in people on application.PlayerId equals person.UserId
                                  where application.SquadId == squadId && application.Status == SquadApplicationStatus.Pending
                                        && application.CreatedAt > sentAfter
                                  orderby application.CreatedAt, application.Id
                                  select new SquadPersonRow(
                                      application.Id, person.UserId, person.ShortName, person.PreferredPosition, person.Jersey, person.SkillLevel,
                                      person.ShowProfileToFriends, played.Any(p => p.PlayerId == person.UserId), application.CreatedAt))
            .ToListAsync(cancellationToken);

        // Dışarıdan oynayanlar: üye ya da başvurmuş olan burada yok.
        var guests = await (from person in people
                            where played.Any(p => p.PlayerId == person.UserId && p.StartsAt >= playedSince)
                                  && !context.Squads.Any(s => s.Id == squadId && s.Members.Any(m => m.UserId == person.UserId))
                                  && !context.SquadApplications.Any(a => a.SquadId == squadId && a.PlayerId == person.UserId
                                      && a.Status == SquadApplicationStatus.Pending && a.CreatedAt > sentAfter)
                            let last = played.Where(p => p.PlayerId == person.UserId).Max(p => p.StartsAt)
                            orderby last descending, person.UserId
                            select new SquadPersonRow(
                                null, person.UserId, person.ShortName, person.PreferredPosition, person.Jersey, person.SkillLevel,
                                person.ShowProfileToFriends,
                                context.SquadInvitations.Any(i => i.SquadId == squadId && i.PlayerId == person.UserId
                                    && i.Status == SquadInvitationStatus.Pending && i.CreatedAt > invitedAfter),
                                last))
            .Take(MaxOnHome * 2).ToListAsync(cancellationToken);

        var isOpen = squad.WantedUntil > now;
        return new SquadApplicationsRow(
            squad.Badge, isOpen ? squad.WantedPositions ?? PositionSet.None : PositionSet.None, isOpen ? squad.WantedUntil : null, squad.Members,
            applications, guests);
    }

    public async Task<IReadOnlyList<MySquadResult>> ListMineAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await (from squad in context.Squads
               join district in context.Districts on squad.DistrictId equals district.Id
               where squad.ClosedAt == null && squad.Members.Any(m => m.UserId == userId)
               orderby squad.Name, squad.Id
               select new MySquadResult(
                   squad.Id, squad.Name, squad.Color, district.Name, squad.Tempo,
                   squad.Members.Where(m => m.UserId == userId).Select(m => m.Role).First(),
                   squad.Members.Count(),
                   context.Matches.Count(m => m.SquadId == squad.Id && m.Status == MatchStatus.Open && m.StartsAt > now
                       && !m.Participations.Any(p => p.PlayerId == userId)
                       && !context.SquadAnswers.Any(a => a.MatchId == m.Id && a.PlayerId == userId))))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MySquadInvitationResult>> ListMyInvitationsAsync(
        Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var oldest = now - SquadInvitation.Lifetime;
        return await (from invitation in context.SquadInvitations
                      join squad in context.Squads on invitation.SquadId equals squad.Id
                      join district in context.Districts on squad.DistrictId equals district.Id
                      join inviter in context.Users on invitation.InvitedById equals inviter.Id
                      where invitation.PlayerId == userId && invitation.Status == SquadInvitationStatus.Pending && invitation.CreatedAt > oldest
                            && squad.ClosedAt == null
                      orderby invitation.CreatedAt descending
                      select new MySquadInvitationResult(
                          invitation.Id, new SquadBadge(squad.Id, squad.Name, squad.Color), district.Name, squad.Tempo, squad.Members.Count(),
                          inviter.ShortName, invitation.CreatedAt + SquadInvitation.Lifetime))
            .ToListAsync(cancellationToken);
    }

    public Task<SquadRole?> GetRoleAsync(Guid squadId, Guid userId, CancellationToken cancellationToken) =>
        context.Squads
            .Where(s => s.Id == squadId && s.ClosedAt == null)
            .SelectMany(s => s.Members)
            .Where(m => m.UserId == userId)
            .Select(m => (SquadRole?)m.Role)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<SquadDetailResult?> GetAsync(Guid squadId, Guid viewerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await GetRoleAsync(squadId, viewerId, cancellationToken) is not { } role)
        {
            return null;
        }

        var manages = role != SquadRole.Player;
        var header = await (from squad in context.Squads
                            join district in context.Districts on squad.DistrictId equals district.Id
                            where squad.Id == squadId
                            select new
                            {
                                squad.Name, squad.Color, squad.DistrictId, DistrictName = district.Name, district.ProvinceId, squad.Tempo, squad.WantedUntil,
                                Played = context.Matches.Count(m => m.SquadId == squadId && m.Status == MatchStatus.Completed),
                            }).SingleAsync(cancellationToken);

        var members = await (from member in context.Squads.Where(s => s.Id == squadId).SelectMany(s => s.Members)
                             join user in context.Users on member.UserId equals user.Id
                             join profile in context.PlayerProfiles on member.UserId equals profile.UserId
                             orderby member.Role, member.JoinedAt, member.UserId
                             select new SquadMemberResult(
                                 manages ? member.UserId : null, // Id yalnızca yöneticiye; ötekilere veritabanından çıkmaz
                                 user.ShortName, profile.PreferredPosition,
                                 profile.JerseyColor != null && profile.JerseyNumber != null
                                     ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                                     : null,
                                 member.Role, member.UserId == viewerId,
                                 context.ActivePlayerProfiles.Any(p => p.UserId == member.UserId)))
            .ToListAsync(cancellationToken);

        var upcoming = await context.Matches
            .Where(m => m.SquadId == squadId && m.Status == MatchStatus.Open && m.StartsAt > now)
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Select(m => new SquadMatchResult(
                m.Id, m.Type, m.StartsAt, m.Capacity, m.Guests.Count() + m.Participations.Count(), m.Venue!.Name, m.Venue.District!.Name,
                context.SquadAnswers.Where(a => a.MatchId == m.Id && a.PlayerId == viewerId).Select(a => (bool?)a.IsComing).FirstOrDefault(),
                m.Participations.Any(p => p.PlayerId == viewerId), m.OrganizerUserId == viewerId, m.RosterAnnouncedAt != null,
                // Kadrodaki üye (organizatör dahil) cevap vermese de "geliyor" sayılır.
                context.Squads.Where(s => s.Id == squadId).SelectMany(s => s.Members).Count(x => m.Participations.Any(p => p.PlayerId == x.UserId)
                    || context.SquadAnswers.Any(a => a.MatchId == m.Id && a.PlayerId == x.UserId && a.IsComing)),
                context.Squads.Where(s => s.Id == squadId).SelectMany(s => s.Members).Count(x => !m.Participations.Any(p => p.PlayerId == x.UserId)
                    && !context.SquadAnswers.Any(a => a.MatchId == m.Id && a.PlayerId == x.UserId)))
            {
                Opponent = context.Squads.Where(s => m.PairingId != null && context.Matches.Any(o => o.PairingId == m.PairingId && o.Id != m.Id && o.SquadId == s.Id))
                    .Select(s => new SquadBadge(s.Id, s.Name, s.Color)).FirstOrDefault(),
                SeeksOpponent = m.SeeksOpponentSince != null,
            })
            .ToListAsync(cancellationToken);

        var oldest = now - SquadInvitation.Lifetime;
        IReadOnlyList<SquadPendingInvitationResult> invitations = !manages
            ? []
            : await (from invitation in context.SquadInvitations
                     join user in context.Users on invitation.PlayerId equals user.Id
                     where invitation.SquadId == squadId && invitation.Status == SquadInvitationStatus.Pending && invitation.CreatedAt > oldest
                     orderby invitation.CreatedAt descending
                     select new SquadPendingInvitationResult(invitation.Id, user.ShortName, invitation.CreatedAt + SquadInvitation.Lifetime))
                .ToListAsync(cancellationToken);

        var last = await (from match in context.Matches
                          where match.SquadId == squadId && match.Pairing!.ScoreAgreedAt != null
                          from opponent in context.Matches.Where(o => o.PairingId == match.PairingId && o.Id != match.Id)
                          join other in context.Squads on opponent.SquadId equals other.Id
                          orderby match.StartsAt descending
                          select new SquadLastResult(
                              match.Id, new SquadBadge(other.Id, other.Name, other.Color), match.ScoreA!.Value, match.ScoreB!.Value, match.StartsAt))
            .Take(5).ToListAsync(cancellationToken);

        return new SquadDetailResult(
            squadId, header.Name, header.Color, header.DistrictId, header.DistrictName, header.ProvinceId, header.Tempo, role, header.Played, members,
            upcoming, invitations)
        {
            Record = (await OpponentQueries.RecordsOf(context, [squadId]).SingleAsync(cancellationToken)).Record,
            LastResults = last,
            OffersToAnswer = !manages ? 0 : await context.SquadOffers.CountAsync(
                o => o.ToSquadId == squadId && o.Status == SquadOfferStatus.Pending && o.ExpiresAt > now, cancellationToken),
            ApplicationsToAnswer = !manages ? 0 : await OpenApplications(now).CountAsync(a => a.SquadId == squadId, cancellationToken),
            SeeksPlayers = header.WantedUntil > now,
        };
    }

    public async Task<(Guid Id, DateTimeOffset ExpiresAt, int JoinedCount)?> GetActiveLinkAsync(
        Guid squadId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var link = await context.SquadLinks
            .Where(l => l.SquadId == squadId && l.RevokedAt == null && l.ExpiresAt > now)
            .Select(l => new { l.Id, l.ExpiresAt, l.JoinedCount })
            .SingleOrDefaultAsync(cancellationToken);
        return link is null ? null : (link.Id, link.ExpiresAt, link.JoinedCount);
    }

    public Task<SquadLinkRow?> GetLinkAsync(Guid linkId, Guid? viewerId, DateTimeOffset now, CancellationToken cancellationToken) =>
        (from link in context.SquadLinks
         join squad in context.Squads on link.SquadId equals squad.Id
         join district in context.Districts on squad.DistrictId equals district.Id
         where link.Id == linkId
         select new SquadLinkRow(
             squad.Id, squad.Name, squad.Color, district.Name, squad.Tempo, squad.Members.Count(),
             context.Users.Where(u => squad.Members.Any(m => m.UserId == u.Id && m.Role == SquadRole.Captain)).Select(u => u.ShortName).FirstOrDefault() ?? "",
             link.ExpiresAt,
             link.RevokedAt == null && link.ExpiresAt > now && squad.ClosedAt == null,
             viewerId != null && squad.Members.Any(m => m.UserId == viewerId),
             viewerId != null && context.UserBlocks.Any(b =>
                 (b.BlockerId == viewerId && squad.Members.Any(m => m.UserId == b.BlockedId && m.Role != SquadRole.Player))
                 || (b.BlockedId == viewerId && squad.Members.Any(m => m.UserId == b.BlockerId && m.Role != SquadRole.Player)))))
        .SingleOrDefaultAsync(cancellationToken);

    public async Task<SquadRosterResult?> GetRosterAsync(Guid matchId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var match = await (from m in context.Matches
                           join squad in context.Squads on m.SquadId equals squad.Id
                           where m.Id == matchId
                           select new
                           {
                               Squad = new SquadBadge(squad.Id, squad.Name, squad.Color), m.StartsAt, VenueName = m.Venue!.Name, m.Capacity,
                               Guests = m.Guests.Count(), m.OrganizerUserId, m.IsListed, m.RosterAnnouncedAt,
                               IsOpen = m.Status == MatchStatus.Open && m.StartsAt > now,
                               Outsiders = context.Users
                                   .Where(u => m.Participations.Any(p => p.PlayerId == u.Id) && !squad.Members.Any(x => x.UserId == u.Id))
                                   .OrderBy(u => u.ShortName).Select(u => u.ShortName).ToList(),
                           }).SingleOrDefaultAsync(cancellationToken);
        if (match is null)
        {
            return null;
        }

        // Takımın bundan önceki, iptal edilmemiş maçı: "geçen maçın kadrosu".
        var lastMatchId = await context.Matches
            .Where(m => m.SquadId == match.Squad.Id && m.Status != MatchStatus.Cancelled && m.StartsAt < match.StartsAt)
            .OrderByDescending(m => m.StartsAt)
            .Select(m => (Guid?)m.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var players = await (from member in context.Squads.Where(s => s.Id == match.Squad.Id).SelectMany(s => s.Members)
                             join user in context.Users on member.UserId equals user.Id
                             join profile in context.ActivePlayerProfiles on member.UserId equals profile.UserId
                             orderby user.ShortName, user.Id
                             select new SquadCandidateResult(
                                 member.UserId, user.ShortName, profile.PreferredPosition,
                                 profile.JerseyColor != null && profile.JerseyNumber != null
                                     ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                                     : null,
                                 context.SquadAnswers.Where(a => a.MatchId == matchId && a.PlayerId == member.UserId)
                                     .Select(a => (bool?)a.IsComing).FirstOrDefault(),
                                 context.Set<MatchParticipation>().Any(p => p.MatchId == matchId && p.PlayerId == member.UserId),
                                 member.UserId == match.OrganizerUserId,
                                 context.Set<MatchParticipation>().Any(p => p.MatchId == lastMatchId && p.PlayerId == member.UserId),
                                 member.Role))
            .ToListAsync(cancellationToken);

        return new SquadRosterResult(
            matchId, match.Squad, match.StartsAt, match.VenueName, match.Capacity, match.Guests, match.IsOpen, match.IsListed, match.RosterAnnouncedAt,
            match.Outsiders, players);
    }

    public async Task<HomeResult> GetHomeAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var upcoming = context.Matches.Where(m => m.Status == MatchStatus.Open && m.StartsAt > now);
        var mine = upcoming.Where(m => m.Participations.Any(p => p.PlayerId == userId));

        var next = await mine
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Select(m => new
            {
                m.Id, m.Type, m.Capacity, m.StartsAt, VenueName = m.Venue!.Name, DistrictName = m.Venue.District!.Name,
                Squad = context.Squads.Where(s => s.Id == m.SquadId).Select(s => new SquadBadge(s.Id, s.Name, s.Color)).FirstOrDefault(),
                IsOrganizer = m.OrganizerUserId == userId, RosterCount = m.Guests.Count() + m.Participations.Count(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        var questions = await (from match in upcoming
                               join squad in context.Squads on match.SquadId equals squad.Id
                               where squad.ClosedAt == null && squad.Members.Any(m => m.UserId == userId)
                                     && !match.Participations.Any(p => p.PlayerId == userId)
                                     && !context.SquadAnswers.Any(a => a.MatchId == match.Id && a.PlayerId == userId)
                               orderby match.StartsAt, match.Id
                               select new
                               {
                                   match.Id, Squad = new SquadBadge(squad.Id, squad.Name, squad.Color), match.Type, match.Capacity, match.StartsAt,
                                   VenueName = match.Venue!.Name, DistrictName = match.Venue.District!.Name,
                                   Coming = squad.Members.Count(x => match.Participations.Any(p => p.PlayerId == x.UserId)
                                       || context.SquadAnswers.Any(a => a.MatchId == match.Id && a.PlayerId == x.UserId && a.IsComing)),
                               })
            .Take(MaxOnHome).ToListAsync(cancellationToken);

        var rosters = await (from match in upcoming
                             join squad in context.Squads on match.SquadId equals squad.Id
                             where squad.ClosedAt == null && match.RosterAnnouncedAt == null
                                   && squad.Members.Any(m => m.UserId == userId && m.Role != SquadRole.Player)
                                   && context.SquadAnswers.Any(a => a.MatchId == match.Id && a.IsComing && a.PlayerId != userId)
                             orderby match.StartsAt, match.Id
                             select new HomeRosterToChoose(
                                 match.Id, new SquadBadge(squad.Id, squad.Name, squad.Color), match.StartsAt,
                                 squad.Members.Count(x => match.Participations.Any(p => p.PlayerId == x.UserId)
                                     || context.SquadAnswers.Any(a => a.MatchId == match.Id && a.PlayerId == x.UserId && a.IsComing)),
                                 squad.Members.Count(x => !match.Participations.Any(p => p.PlayerId == x.UserId)
                                     && !context.SquadAnswers.Any(a => a.MatchId == match.Id && a.PlayerId == x.UserId))))
            .Take(MaxOnHome).ToListAsync(cancellationToken);

        var approvalSince = now - MatchRules.StatsApprovalWindow;
        var approvals = await context.Matches
            .Where(m => m.OrganizerUserId == userId && m.Status == MatchStatus.Completed && m.CompletedAt >= approvalSince
                        && m.Participations.Any(p => p.Attendance == Attendance.Present && p.DeclaredGoals != null && p.ApprovedGoals == null))
            .OrderByDescending(m => m.StartsAt).ThenBy(m => m.Id)
            .Select(m => new HomeStatsToApprove(
                m.Id, m.StartsAt, m.Venue!.Name,
                m.Participations.Count(p => p.Attendance == Attendance.Present && p.DeclaredGoals != null && p.ApprovedGoals == null)))
            .Take(MaxOnHome).ToListAsync(cancellationToken);

        return new HomeResult(
            next is null
                ? null
                : new HomeNextMatch(
                    next.Id, next.Type, MatchSizes.TeamSizeOf(next.Type, next.Capacity), next.StartsAt, next.VenueName, next.DistrictName, next.Squad,
                    next.IsOrganizer, next.RosterCount, next.Capacity),
            next is null ? 0 : await mine.CountAsync(cancellationToken),
            [.. questions.Select(q => new HomeQuestion(
                q.Id, q.Squad, q.Type, MatchSizes.TeamSizeOf(q.Type, q.Capacity), q.StartsAt, q.VenueName, q.DistrictName, q.Coming))],
            rosters, approvals)
        {
            Offers = await ListOffersAsync(userId, now, cancellationToken),
            Applications = await ListApplicationsAsync(userId, now, cancellationToken),
            ScoresToApprove = await ListScoresAsync(userId, now - MatchRules.StatsApprovalWindow, cancellationToken),
        };
    }

    /// <summary>Cevap bekleyen başvurular: süresi dolmamış, sahibinin hesabı etkin.</summary>
    private IQueryable<SquadApplication> OpenApplications(DateTimeOffset now)
    {
        var sentAfter = now - SquadApplication.Lifetime;
        return context.SquadApplications.Where(a => a.Status == SquadApplicationStatus.Pending && a.CreatedAt > sentAfter
            && context.ActivePlayerProfiles.Any(p => p.UserId == a.PlayerId));
    }

    private async Task<IReadOnlyList<HomeApplications>> ListApplicationsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var open = OpenApplications(now);
        return await context.Squads
            .Where(s => s.ClosedAt == null && s.Members.Any(m => m.UserId == userId && m.Role != SquadRole.Player) && open.Any(a => a.SquadId == s.Id))
            .OrderBy(s => s.Name).ThenBy(s => s.Id)
            .Select(s => new HomeApplications(new SquadBadge(s.Id, s.Name, s.Color), open.Count(a => a.SquadId == s.Id)))
            .Take(MaxOnHome).ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<HomeOffers>> ListOffersAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.Squads
            .Where(s => s.ClosedAt == null && s.Members.Any(m => m.UserId == userId && m.Role != SquadRole.Player)
                && context.SquadOffers.Any(o => o.ToSquadId == s.Id && o.Status == SquadOfferStatus.Pending && o.ExpiresAt > now))
            .OrderBy(s => s.Name).ThenBy(s => s.Id)
            .Select(s => new HomeOffers(
                new SquadBadge(s.Id, s.Name, s.Color),
                context.SquadOffers.Count(o => o.ToSquadId == s.Id && o.Status == SquadOfferStatus.Pending && o.ExpiresAt > now)))
            .Take(MaxOnHome).ToListAsync(cancellationToken);

    private async Task<IReadOnlyList<HomeScoreToApprove>> ListScoresAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken) =>
        await (from match in context.Matches
               where match.PairingId != null && match.Pairing!.ScoreBy != null && match.Pairing.ScoreAgreedAt == null
                     && match.Pairing.ScoreBy != match.PairingSide
                     && match.Pairing.Matches.Any(m => m.CompletedAt != null) && !match.Pairing.Matches.Any(m => m.CompletedAt < since)
                     && (match.OrganizerUserId == userId
                         || context.Squads.Any(s => s.Id == match.SquadId && s.ClosedAt == null
                             && s.Members.Any(m => m.UserId == userId && m.Role != SquadRole.Player)))
               from opponent in context.Matches.Where(o => o.PairingId == match.PairingId && o.Id != match.Id)
               join other in context.Squads on opponent.SquadId equals other.Id
               orderby match.StartsAt descending
               select new HomeScoreToApprove(
                   match.Id, other.Name,
                   match.PairingSide == Team.A ? match.Pairing!.ScoreA!.Value : match.Pairing!.ScoreB!.Value,
                   match.PairingSide == Team.A ? match.Pairing!.ScoreB!.Value : match.Pairing!.ScoreA!.Value, match.StartsAt))
            .Take(MaxOnHome).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ReportedSquadResult>> ListReportedAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.Squads
            .Where(s => context.SquadReports.Any(r => r.SquadId == s.Id && r.ReviewedAt == null))
            .OrderBy(s => context.SquadReports.Where(r => r.SquadId == s.Id && r.ReviewedAt == null).Min(r => r.CreatedAt))
            .Take(200)
            .Select(s => new ReportedSquadResult(
                s.Id, s.Name, s.ClosedAt != null, s.Members.Count(),
                context.Matches.Count(m => m.SquadId == s.Id && m.Status == MatchStatus.Open && m.StartsAt > now),
                context.SquadReports.Where(r => r.SquadId == s.Id && r.ReviewedAt == null).Min(r => r.CreatedAt),
                context.SquadReports.Where(r => r.SquadId == s.Id && r.ReviewedAt == null).OrderBy(r => r.CreatedAt)
                    .Select(r => new SquadReportRow(r.SquadName, r.Note, r.CreatedAt)).ToList()))
            .ToListAsync(cancellationToken);
}
