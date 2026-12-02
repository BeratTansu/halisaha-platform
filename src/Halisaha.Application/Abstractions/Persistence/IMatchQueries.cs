using Halisaha.Application.Queries.Matches;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Maç okuma sorguları (Dilim 7). Entity yüklemez, doğrudan projeksiyon yapar (Karar 6).</summary>
public interface IMatchQueries
{
    /// <summary>
    /// Tek maç, iptal ya da tamamlanmış olsa da; yoksa <c>null</c>. Tek SQL komutu: saha, ilçe, il, organizatörün adı ve
    /// kadro sayısı aynı sorguda gelir. Kadronun kendisi gelmez (Dilim 8).
    /// </summary>
    Task<MatchSnapshot?> GetAsync(Guid matchId, CancellationToken cancellationToken);
}
