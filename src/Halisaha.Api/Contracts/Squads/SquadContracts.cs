using Halisaha.Application.Commands.Squads;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Squads;

/// <summary><c>POST /api/squads</c> ve <c>PUT /api/squads/{id}</c> gövdesi. Kaptan gövdeden değil token'dan; gelse de bağlanacak yer yok.</summary>
public sealed record SquadRequest(string? Name, int? DistrictId, JerseyColor? Color, Tempo? Tempo = null);

public sealed record SquadCreatedResponse(Guid Id);

/// <summary>Kişisel davet: <c>{ playerId }</c> (arkadaşın ya da birlikte oynadığın biri) ya da <c>{ playerCode }</c>, tam olarak biri.</summary>
public sealed record SquadInvitationRequest(Guid? PlayerId = null, string? PlayerCode = null);

public sealed record SquadPlayerRequest(Guid PlayerId);

public sealed record DeputyRequest(bool Enabled);

/// <summary>"Var mısın?" cevabı.</summary>
public sealed record AnswerRequest(bool? Coming);

public sealed record AnnounceRosterRequest(IReadOnlyList<Guid>? PlayerIds, bool ListOpenSpots = false);

/// <summary>Not serbest metin: log'da görünmez.</summary>
public sealed record SquadReportRequest(string? Note = null)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Note = ***");
        return true;
    }
}

public sealed record ModerateSquadRequest(SquadModerationAction? Action);
