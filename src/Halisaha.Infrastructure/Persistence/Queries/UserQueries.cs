using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Authorization;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Queries.Players;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>
/// Okuma sorguları entity yüklemez, doğrudan DTO'ya projeksiyon yapar (Karar 6): change tracker'a bir şey girmez,
/// yalnızca gereken kolonlar okunur. Tek SQL komutu (UserQueriesTests ve MeEndpointTests komut sayısını ölçer).
/// </summary>
internal sealed class UserQueries(HalisahaDbContext context) : IUserQueries
{
    public Task<MeResult?> GetMeAsync(Guid userId, CancellationToken cancellationToken) =>
        (from user in context.Users
         where user.Id == userId
         // Profil isteğe bağlı (Admin'de yok): LEFT JOIN. ApplicationUser'da profile navigation yok
         // (Domain, Identity tipini bilmez); join açıkça yazılır.
         join profile in context.PlayerProfiles on user.Id equals profile.UserId into profiles
         from profile in profiles.DefaultIfEmpty()
         select new MeResult(
             user.Id,
             // Register her zaman yazar; Identity'nin tipi nullable.
             user.Email!,
             user.FirstName,
             user.LastName,
             user.PhoneNumber,
             user.ShowPhoneOnRoster,
             // Ayrı bir sorgu değil, aynı komutun içinde EXISTS alt sorgusu (tek SQL komutu kuralı korunur).
             context.UserRoles.Any(userRole => userRole.UserId == user.Id
                 && context.Roles.Any(role => role.Id == userRole.RoleId && role.Name == Roles.Admin)),
             profile == null
                 ? null
                 : new PlayerProfileSummary(
                     profile.PreferredPosition,
                     profile.SkillLevel,
                     new LocationSummary(profile.PreferredDistrict!.Id, profile.PreferredDistrict.Name),
                     new LocationSummary(profile.PreferredDistrict.Province!.Id, profile.PreferredDistrict.Province.Name),
                     // Silinmiş hesabın kodu yok (Dilim 17); profil özeti yine string ister. Silinmiş hesap en çok 15 dk'lık
                     // token'la buraya gelebilir, boş kod görür.
                     profile.Code ?? string.Empty,
                     null,
                     profile.Side,
                     profile.SecondaryPosition,
                     // Dilim 22: cevaplar aynı komutta (LEFT JOIN); hesap handler'da.
                     profile.AssessmentAnswers.Select(a => new AssessmentAnswerRow(a.Question, a.Answer)).ToList(),
                     null)
                 {
                     NeedsPosition = !profile.PositionChosen,
                     // Dilim 22: aynı komutta alt sorgular; kadrodaki sayım da aynı (MatchQueries.GetRosterAsync).
                     MatchRecord = new MatchRecordSummary(
                         profile.ShowMatchRecord,
                         context.Matches.Count(m => m.Status == MatchStatus.Completed
                             && m.Participations.Any(p => p.PlayerId == profile.UserId && p.Attendance == Attendance.Present)),
                         context.Matches.SelectMany(m => m.Mvps).Count(x => x.PlayerId == profile.UserId)),
                     ShowProfileToFriends = profile.ShowProfileToFriends,
                     ReadReceipts = profile.ReadReceipts,
                     Jersey = profile.JerseyColor != null && profile.JerseyNumber != null
                         ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                         : null,
                 })
         {
             HasPassword = user.PasswordHash != null,
         })
        .SingleOrDefaultAsync(cancellationToken);

    // Dilim 22: silinmiş hesabın profili yok sayılır (cevapları da zaten silindi); Parti 2'den beri askıdakinin de.
    public async Task<AssessmentSnapshot?> GetAssessmentAsync(Guid userId, CancellationToken cancellationToken)
    {
        var row = await context.ActivePlayerProfiles
            .Where(p => p.UserId == userId)
            .Select(p => new
            {
                p.PreferredPosition,
                p.Side,
                p.SecondaryPosition,
                p.SkillLevel,
                p.AssessedAt,
                Answers = p.AssessmentAnswers.Select(a => new AssessmentAnswerRow(a.Question, a.Answer)).ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new AssessmentSnapshot(
                row.PreferredPosition, row.Side, row.SecondaryPosition, row.SkillLevel, row.AssessedAt,
                row.Answers.ToDictionary(a => a.Question, a => a.Answer));
    }

    public Task<PlayerLookupResult?> FindPlayerByCodeAsync(string code, CancellationToken cancellationToken) =>
        // Parti 2: askıdakinin kodu durur (kaldırınca geri gelir) ama aramada bulunmaz; silinmişin kodu zaten yok.
        (from profile in context.ActivePlayerProfiles
         join user in context.Users on profile.UserId equals user.Id
         where profile.Code == code
         select new PlayerLookupResult(
             profile.UserId,
             // G1: "Ad S." burada da; kodu bilen tam adı öğrenmez.
             user.ShortName,
             profile.PreferredPosition))
        .SingleOrDefaultAsync(cancellationToken);

    // AnyAsync entity yüklemez (SELECT EXISTS). Parti 2: "etkin profil" (silinmemiş ve askıda değil).
    public Task<bool> NeedsPositionAsync(Guid userId, CancellationToken cancellationToken) =>
        context.PlayerProfiles.AnyAsync(p => p.UserId == userId && !p.PositionChosen, cancellationToken);

    public Task<bool> HasPlayerProfileAsync(Guid userId, CancellationToken cancellationToken) =>
        context.ActivePlayerProfiles.AnyAsync(p => p.UserId == userId, cancellationToken);

    public Task<bool> IsSuspendedAsync(Guid userId, CancellationToken cancellationToken) =>
        context.PlayerProfiles.AnyAsync(p => p.UserId == userId && p.SuspendedAt != null, cancellationToken);

    // Nullable'a projeksiyon: profil yoksa SingleOrDefault 0 değil null döner.
    public Task<int?> GetPreferredDistrictIdAsync(Guid userId, CancellationToken cancellationToken) =>
        context.PlayerProfiles
            .Where(p => p.UserId == userId)
            .Select(p => (int?)p.PreferredDistrictId)
            .SingleOrDefaultAsync(cancellationToken);
}
