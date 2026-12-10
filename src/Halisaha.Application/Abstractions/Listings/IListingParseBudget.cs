namespace Halisaha.Application.Abstractions.Listings;

/// <summary>
/// Bütün uygulamanın günlük ilan çözümleme tavanı (karar 19-3). IP başına dakikalık limit Api'de; bu, bedava katmanın
/// günlük kotasını (ve ileride parayı) korur. Doluysa istek modele gitmez.
/// </summary>
public interface IListingParseBudget
{
    /// <summary>Bugün için bir hak ayırır; tavan dolmuşsa <c>false</c>.</summary>
    bool TryConsume();
}
