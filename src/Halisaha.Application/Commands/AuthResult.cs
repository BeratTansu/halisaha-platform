using Halisaha.Application.Abstractions.Identity;

namespace Halisaha.Application.Commands;

/// <summary>
/// Kimliği doğrulanmış kullanıcıya dönen sonuç (L7). Login, Register ve (Dilim 11'den beri) yenileme döner: kısa
/// ömürlü access token ve oturumun refresh token'ı. İkisinin de ToString'i maskelidir (<see cref="AccessToken"/>,
/// <see cref="IssuedRefreshToken"/>), bu record loglansa da token görünmez.
/// </summary>
public sealed record AuthResult(Guid UserId, AccessToken AccessToken, IssuedRefreshToken RefreshToken);
