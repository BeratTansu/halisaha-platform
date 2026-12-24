using System.ComponentModel.DataAnnotations;

namespace Halisaha.Api.Contracts.Matches;

/// <summary><c>PUT /api/matches/{id}/weekly</c> gövdesi (Dilim 35): <c>{ "enabled": true }</c>. Eksik alan sessizce "kapat" olmasın: 400.</summary>
public sealed record WeeklyRequest([Required] bool? Enabled);
