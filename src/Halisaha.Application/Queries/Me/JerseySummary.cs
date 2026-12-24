using Halisaha.Domain.Enums;

namespace Halisaha.Application.Queries.Me;

/// <summary>Bir oyuncunun forması, okuma cevaplarında (Dilim 29): kadro, arkadaşlar, profil.</summary>
public sealed record JerseySummary(JerseyColor Color, int Number);
