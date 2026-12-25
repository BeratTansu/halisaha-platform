namespace Halisaha.Application.Abstractions.Squads;

/// <summary>
/// Takım davet bağlantısının belirteci (Karar 42-3). Arkadaş bağlantısıyla aynı yöntem, ayrı amaç: birinin belirteci ötekinde çözülmez.
/// </summary>
public interface ISquadLinkTokens
{
    string Issue(Guid linkId);

    /// <summary>Bozuk, kırpılmış ya da başka anahtarla üretilmiş belirteçte <c>false</c>.</summary>
    bool TryRead(string? token, out Guid linkId);
}
