using Halisaha.Application.Queries.GetMe;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Kullanıcı okuma sorguları: <c>GET /api/me</c> ve oyuncu profili var mı (Dilim 7).</summary>
public interface IUserQueries
{
    /// <summary>
    /// Kullanıcıyı, varsa oyuncu profilini, ilçe ve il adlarıyla birlikte tek SQL komutunda getirir.
    /// Kullanıcı yoksa <c>null</c>.
    /// </summary>
    Task<MeResult?> GetMeAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Kullanıcının oyuncu profili var mı. Karar 2: oyuncu olmanın göstergesi rol değil profildir; maç açmak gibi
    /// profil gerektiren işlemler bunu sorar (admin'in profili yoktur).
    /// </summary>
    Task<bool> HasPlayerProfileAsync(Guid userId, CancellationToken cancellationToken);
}
