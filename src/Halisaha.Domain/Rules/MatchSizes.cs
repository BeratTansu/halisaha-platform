using Halisaha.Domain.Common;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Rules;

/// <summary>
/// "Kaça kaç?" (Dilim 16, karar C). Organizatör maçı halısaha dilinde tanımlar: "7'ye 7". Kapasite, platformdan dolacak yer
/// sayısıdır ve buradan hesaplanır: karma maçta iki takım da platformdan (2 × 7 = 14), rakipli maçta yalnızca bizim takım (7);
/// rakip takım platformda değil. Böylece kapasite her iki türde tek anlama gelir ve eksik oyuncu hesabı değişmez.
/// </summary>
public static class MatchSizes
{
    /// <summary>Takım büyüklüğünden kapasite. Aralık dışı büyüklük 400 <c>match.invalid_team_size</c>.</summary>
    public static int CapacityOf(MatchType type, int teamSize)
    {
        if (teamSize is < MatchRules.MinTeamSize or > MatchRules.MaxTeamSize)
        {
            throw DomainException.Validation(
                "match.invalid_team_size", $"Team size must be between {MatchRules.MinTeamSize} and {MatchRules.MaxTeamSize}.");
        }

        return type == MatchType.Mixed ? teamSize * 2 : teamSize;
    }

    /// <summary>Kapasiteden takım büyüklüğü: karma maçta yarısı, rakipli maçta kendisi.</summary>
    public static int TeamSizeOf(MatchType type, int capacity) => type == MatchType.Mixed ? capacity / 2 : capacity;
}
