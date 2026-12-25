using Halisaha.Application.Queries.Me;
using Halisaha.Application.Queries.Squads;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Takımın okuma tarafı (Karar 42): projeksiyon, varlık yüklemez.</summary>
public interface ISquadQueries
{
    Task<Guid?> GetLinkSquadIdAsync(Guid linkId, CancellationToken cancellationToken);
    Task<Guid?> GetInvitationSquadIdAsync(Guid invitationId, CancellationToken cancellationToken);

    /// <summary>Başvurunun takımı ve sahibi: kilitlerden önce, hangi satırların kilitleneceğini bilmek için.</summary>
    Task<(Guid SquadId, Guid PlayerId)?> GetApplicationEndsAsync(Guid applicationId, CancellationToken cancellationToken);

    /// <summary>İlçenin ilinde topçu arayanlar, bekleyen başvurularım ve son 14 günde birlikte oynadığım takımlar; engelli olanlar yok.</summary>
    Task<IReadOnlyList<SeekingSquadResult>> SearchSeekingAsync(
        int districtId, Guid viewerId, DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>"Topçu arıyoruz" sayfası; yetkiye handler bakar.</summary>
    Task<SquadApplicationsRow> GetApplicationsAsync(Guid squadId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Açık takımlarım, ada göre.</summary>
    Task<IReadOnlyList<MySquadResult>> ListMineAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<IReadOnlyList<MySquadInvitationResult>> ListMyInvitationsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Üye olmayana ve kapanmış takımda <c>null</c>.</summary>
    Task<SquadDetailResult?> GetAsync(Guid squadId, Guid viewerId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Etkin bağlantı: Id, süresi, katılan sayısı; yoksa <c>null</c>.</summary>
    Task<(Guid Id, DateTimeOffset ExpiresAt, int JoinedCount)?> GetActiveLinkAsync(Guid squadId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<SquadLinkRow?> GetLinkAsync(Guid linkId, Guid? viewerId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Kişinin takımdaki rolü; üye değilse, takım yok ya da kapalıysa <c>null</c>.</summary>
    Task<Domain.Enums.SquadRole?> GetRoleAsync(Guid squadId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Kadro seçme ekranı; maç yoksa ya da takım maçı değilse <c>null</c>. Yetkiye handler bakar.</summary>
    Task<SquadRosterResult?> GetRosterAsync(Guid matchId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<HomeResult> GetHomeAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<IReadOnlyList<ReportedSquadResult>> ListReportedAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
