namespace Halisaha.Application.Abstractions.Friends;

/// <summary>
/// Davet bağlantısının adresindeki belirteç (Dilim 26). Bağlantı satırının Id'sinden sunucu anahtarıyla üretilir ve çözülür;
/// veritabanında saklanmaz. Aynı bağlantı için her çağrı farklı ama hepsi geçerli bir belirteç verebilir.
/// </summary>
public interface IFriendLinkTokens
{
    string Issue(Guid linkId);

    /// <summary>Bozuk, kırpılmış ya da başka anahtarla üretilmiş belirteçte <c>false</c>.</summary>
    bool TryRead(string? token, out Guid linkId);
}
