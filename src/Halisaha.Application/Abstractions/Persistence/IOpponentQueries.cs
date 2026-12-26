using Halisaha.Application.Commands.Opponents;
using Halisaha.Application.Queries.Opponents;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Rakip bulmanın okuma tarafı (Karar 42, Paket 2): projeksiyon, varlık yüklemez.</summary>
public interface IOpponentQueries
{
    /// <summary>İlçenin ilindeki açık ilanlar ve rakip arayan maçlar; ilçedekiler, sonra yakın günler önce. Kaptanıyla engeli olan takım yok.</summary>
    Task<IReadOnlyList<OpponentAdResult>> SearchAsync(int districtId, Guid viewerId, DateTimeOffset now, int limit, CancellationToken cancellationToken);
    Task<SquadBoardResult> GetBoardAsync(Guid squadId, Guid viewerId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>İlan kapandıysa, maç artık aramıyorsa, bağlantı ya da takım yoksa <c>null</c>.</summary>
    Task<OfferTargetResult?> GetTargetAsync(Guid fromSquadId, OfferTarget target, DateTimeOffset now, CancellationToken cancellationToken);
    Task<PairingRow?> GetPairingAsync(Guid matchId, Guid viewerId, DateTimeOffset now, CancellationToken cancellationToken);
}
