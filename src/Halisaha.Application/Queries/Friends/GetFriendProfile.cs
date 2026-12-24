using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Friends;

/// <summary>Sorgunun satırı: arkadaşlık ve arkadaşın profil bilgisi; sayılar SQL'de.</summary>
public sealed record FriendProfileRow(
    Guid UserId,
    string DisplayName,
    DateTimeOffset Since,
    bool Visible,
    Position Position,
    Position? SecondaryPosition,
    PlayingSide Side,
    int SkillLevel,
    int Matches,
    int Mvps)
{
    /// <summary>Dilim 30: onaylanmış toplam gol ve asist.</summary>
    public int Goals { get; init; }

    public int Assists { get; init; }

    /// <summary>Dilim 29: forma rengi ve numarası; seçilmediyse <c>null</c> (baş harfler görünür).</summary>
    public JerseySummary? Jersey { get; init; }
}

/// <summary>Görünen kısım; profil gizliyse yalnızca ad ve ne zamandan beri arkadaş olduğunuz.</summary>
public sealed record FriendProfileDetails(
    Position Position, Position? SecondaryPosition, PlayingSide Side, int Matches, int Mvps, int? Level, int Goals = 0, int Assists = 0);

/// <summary>Arkadaşın profili (A6). <see cref="Details"/> <c>null</c> = "Bu profil gizli" (B5). <c>Level</c> <c>null</c> = "Henüz belli değil".</summary>
public sealed record FriendProfileResult(Guid UserId, string DisplayName, DateTimeOffset Since, FriendProfileDetails? Details)
{
    /// <summary>Dilim 29: forma, profil gizliyken de görünür (kadroda da görünüyor).</summary>
    public JerseySummary? Jersey { get; init; }
}

public sealed record GetFriendProfileQuery(Guid ActorId, Guid FriendId);

/// <summary>
/// Yalnızca arkadaşın (değilse 404 <c>friend.not_found</c>: kim olduğu, var olup olmadığı sızmaz). Gizliyse puan sorgusu hiç çalışmaz.
/// Seviye: 3 sayılan puandan sonra güç, tam sayı (FriendshipPolicy.VisibleLevel); ondalık ve tek tek puan dışarı çıkmaz.
/// </summary>
public sealed class GetFriendProfileHandler(IFriendQueries friends, IPlayerStatsQueries stats)
{
    public async Task<FriendProfileResult> HandleAsync(GetFriendProfileQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var row = await friends.GetProfileAsync(query.ActorId, query.FriendId, cancellationToken) ?? throw FriendErrors.NotFriend();
        if (!row.Visible)
        {
            return new FriendProfileResult(row.UserId, row.DisplayName, row.Since, null) { Jersey = row.Jersey };
        }

        var snapshot = (await stats.GetAsync([row.UserId], cancellationToken)).GetValueOrDefault(row.UserId);
        var level = FriendshipPolicy.VisibleLevel(row.SkillLevel, snapshot?.RatingAverage, snapshot?.RatingCount ?? 0);
        return new FriendProfileResult(
            row.UserId, row.DisplayName, row.Since,
            new FriendProfileDetails(row.Position, row.SecondaryPosition, row.Side, row.Matches, row.Mvps, level, row.Goals, row.Assists))
        {
            Jersey = row.Jersey,
        };
    }
}
