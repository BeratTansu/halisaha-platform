using System.Security.Cryptography;
using Halisaha.Application.Abstractions.Friends;
using Halisaha.Application.Abstractions.Squads;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace Halisaha.Infrastructure.Friends;

/// <summary>
/// Davet bağlantısı belirteci (Dilim 26): bağlantı satırının Id'si Data Protection ile şifrelenip imzalanır (parola sıfırlama
/// belirteciyle aynı anahtar deposu, ayrı amaç). Veritabanında belirteç yok: tabloyu okuyan biri bağlantı adresi üretemez.
/// Süre ve iptal belirteçte değil satırda: iptal edilen bağlantının eski belirteçleri de geçersiz olur.
/// </summary>
internal sealed class FriendLinkTokens(IDataProtectionProvider dataProtection)
    : LinkTokens(dataProtection, "Halisaha.Friends.InviteLink.v1"), IFriendLinkTokens;

/// <summary>Takım davet bağlantısı (Karar 42-3): aynı yöntem, ayrı amaç.</summary>
internal sealed class SquadLinkTokens(IDataProtectionProvider dataProtection)
    : LinkTokens(dataProtection, "Halisaha.Squads.InviteLink.v1"), ISquadLinkTokens;

internal abstract class LinkTokens(IDataProtectionProvider dataProtection, string purpose)
{
    private readonly IDataProtector _protector = dataProtection.CreateProtector(purpose);

    public string Issue(Guid linkId) => WebEncoders.Base64UrlEncode(_protector.Protect(linkId.ToByteArray()));

    public bool TryRead(string? token, out Guid linkId)
    {
        linkId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(token) || token.Length > 512)
        {
            return false;
        }

        try
        {
            var payload = _protector.Unprotect(WebEncoders.Base64UrlDecode(token));
            if (payload.Length != 16)
            {
                return false;
            }

            linkId = new Guid(payload);
            return true;
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return false; // bozuk, kırpılmış ya da başka bir anahtarla üretilmiş
        }
    }
}
