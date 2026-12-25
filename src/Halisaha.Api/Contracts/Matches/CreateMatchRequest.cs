using Halisaha.Application.Commands.Matches;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// <c>POST /api/matches</c> gövdesi. Bilerek olmayanlar: organizatör (token'dan), Id, durum. Gelseler de bağlanacak
/// yer yok (mass assignment; testli). <c>startsAt</c> saat farkıyla gelir (<c>2026-12-05T20:00:00+03:00</c>);
/// domain UTC'ye çevirir, cevaplar UTC döner, yerel saate çevirmek istemcinin işi.
/// <c>teamSize</c> "kaça kaç" (7 = 7'ye 7); kapasiteyi sunucu hesaplar (Dilim 16).
/// <c>externalPlayerCount</c> isteğe bağlı: "senin dışında kaç kişi getiriyorsun", varsayılan 0.
/// <c>guests</c> (Dilim 17) isteğe bağlı: <c>[{ name, position }]</c>; geldiyse +1'ler bunlar (ad sunucuda "Eren E." olur),
/// sayı da geldiyse ikisi aynı olmalı. <c>pricePerPlayer</c> (Dilim 34) isteğe bağlı: kişi başı ücret, tam TL (1–5000).
/// <c>repeatsWeekly</c> (Dilim 35) isteğe bağlı: maç her hafta kendiliğinden yeniden açılır.
/// <c>tempo</c> ve <c>squadId</c> (Karar 42) isteğe bağlı: takımın adına açılan maç; üyelere "var mısın?" sorulur.
/// </summary>
public sealed record CreateMatchRequest(
    int VenueId,
    MatchType? Type,
    DateTimeOffset? StartsAt,
    int? TeamSize,
    int ExternalPlayerCount = 0,
    string? Description = null,
    IReadOnlyList<GuestInput?>? Guests = null,
    int? PricePerPlayer = null,
    bool RepeatsWeekly = false,
    Domain.Enums.Tempo? Tempo = null,
    Guid? SquadId = null,
    bool SeekOpponent = false)
{
    public CreateMatchCommand ToCommand(Guid actorId) =>
        new(actorId, VenueId, Type, StartsAt, TeamSize, ExternalPlayerCount, Description, Guests, PricePerPlayer, RepeatsWeekly, Tempo, SquadId, SeekOpponent);

    // Açıklama serbest metin (kişisel veri içerebilir): MVC Trace log'unda görünmesin (LoginRequest kalıbı).
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"VenueId = {VenueId}, Type = {Type}, StartsAt = {StartsAt:O}, TeamSize = {TeamSize}, ");
        builder.Append($"ExternalPlayerCount = {ExternalPlayerCount}, Description = ***, Guests = {Guests?.Count}");
        return true;
    }
}

/// <summary><c>POST /api/matches</c> cevabı: yalnızca yeni Id; maç <c>Location</c> adresinden okunur.</summary>
public sealed record MatchCreatedResponse(Guid Id);
