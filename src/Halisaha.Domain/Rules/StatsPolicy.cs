using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Organizatörün bir oyuncu için kararı. <paramref name="Seen"/>: ekranda gördüğü beyan (değiştiyse 409);
/// <paramref name="Approved"/>: onayladığı değer, aynıysa "doğru", farklıysa düzeltme.
/// </summary>
public sealed record StatApproval(Guid PlayerId, StatLine Seen, StatLine Approved);

/// <summary>+1'in golü ve asisti; organizatör yazar.</summary>
public sealed record GuestStat(Guid GuestId, StatLine Line);

/// <summary>
/// Skor, gol ve asist (Dilim 30, Karar 38). "Geldi" olan her oyuncu yalnızca kendi golünü ve asistini yazar (7 gün), onaylanana kadar
/// değiştirir; organizatör skoru girer ve onaylar ya da düzeltir (14 gün, düzeltmesini de değiştirebilir). Değişmez: onaylanmış goller
/// ve asistler, takım takım, o takımın skorunu geçemez; az olabilir (kendi kalesine gol, hatırlanmayan gol). Beyanda sınır yok.
/// Seviyeye, öneriye ve dengelemeye etkisi yok.
/// Hata sırası: Şekil (400) → Kim (403) → Ne zaman (409) → Ne (409). Bütün kontroller ilk değişiklikten önce.
/// </summary>
public static class StatsPolicy
{
    /// <summary>Oyuncunun kendi beyanı. Organizatör de oyuncudur: kendi beyanı aynı listede onayını bekler.</summary>
    public static void Declare(Match match, Guid playerId, StatLine line, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        var participation = match.ParticipationOf(playerId) ?? throw StatsErrors.NotParticipant();
        EnsureOpen(match, PostMatchWindows.Of(match.Status, match.CompletedAt, now).StatsDeclarationOpen);

        if (participation.Attendance != Attendance.Present)
        {
            throw StatsErrors.NotPresent();
        }

        if (participation.Approved is not null)
        {
            throw StatsErrors.AlreadyApproved();
        }

        // Organizatöre ilk bekleyende bir kez: 14 oyuncu 14 bildirim olmasın. Liste boşalınca bir sonraki beyan yeniden haber verir.
        // Kendi beyanı sayılmaz: Ahmet önce kendi golünü yazarsa Mert'inkini yine duyar.
        var firstInLine = !match.Participations.Any(p => p.IsAwaitingApproval && p.PlayerId != match.OrganizerUserId);
        participation.Declare(line);
        if (firstInLine)
        {
            match.Notify(NotificationType.StatsAwaitingApproval, match.OrganizerUserId, playerId, now);
        }
    }

    /// <summary>Skoru girer ya da düzeltir. Onaylanmış gollerin altına inemez.</summary>
    public static void EnterScore(Match match, Guid actorId, MatchScore score, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        match.EnsureOrganizer(actorId);
        if (match.PairingId is not null)
        {
            // Karar 42-7: rakibi platformda olan maçın skoru tek taraflı yazılmaz (MatchPairing.ProposeScore).
            throw new InvalidOperationException($"The score of match {match.Id} is agreed with its opponent.");
        }

        EnsureOpen(match, PostMatchWindows.Of(match.Status, match.CompletedAt, now).StatsApprovalOpen);
        EnsureFits(Lines(match), score);

        match.RecordScore(score);
    }

    /// <summary>Onay: hepsi ya da hiçbiri. "Hepsi doğru" ve tek tek düzeltme aynı komut; +1'lerinki de burada yazılır.</summary>
    public static void Approve(
        Match match, Guid actorId, IReadOnlyCollection<StatApproval> players, IReadOnlyCollection<GuestStat> guests, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(guests);
        if (players.Select(p => p.PlayerId).Distinct().Count() != players.Count || guests.Select(g => g.GuestId).Distinct().Count() != guests.Count)
        {
            throw StatsErrors.DuplicatePlayer();
        }

        match.EnsureOrganizer(actorId);
        EnsureOpen(match, PostMatchWindows.Of(match.Status, match.CompletedAt, now).StatsApprovalOpen);
        var score = match.Score ?? throw StatsErrors.ScoreRequired();

        foreach (var approval in players)
        {
            var participation = match.ParticipationOf(approval.PlayerId);
            if (participation?.Attendance != Attendance.Present)
            {
                throw StatsErrors.NotPresent();
            }

            if ((participation.Declared ?? throw StatsErrors.NotDeclared()) != approval.Seen)
            {
                throw StatsErrors.DeclarationChanged();
            }
        }

        if (guests.Any(g => match.Guests.All(existing => existing.Id != g.GuestId)))
        {
            throw StatsErrors.GuestNotFound();
        }

        var byPlayer = players.ToDictionary(p => p.PlayerId, p => p.Approved);
        var byGuest = guests.ToDictionary(g => g.GuestId, g => g.Line);
        EnsureFits(Lines(match, byPlayer, byGuest), score);

        foreach (var (playerId, line) in byPlayer)
        {
            var participation = match.ParticipationOf(playerId)!;
            var changed = participation.Approved != line;
            participation.Approve(line);

            // Yalnızca yazdığından farklı bir değer onaylanınca haber; aynı düzeltmeyi yeniden kaydetmek ikinci haber değil.
            if (changed && participation.Declared != line)
            {
                match.Notify(NotificationType.StatsCorrected, playerId, actorId, now);
            }
        }

        foreach (var guest in match.Guests)
        {
            if (byGuest.TryGetValue(guest.Id, out var line))
            {
                guest.RecordStats(line);
            }
        }
    }

    /// <summary>Oynanan kadro düzeltilince: onaylı goller yeni takımlarıyla da skora sığmalı (değilse önce goller ya da skor düzelir).</summary>
    internal static void EnsureStillFits(Match match, LineupPlan correction)
    {
        if (match.Score is not { } score)
        {
            return;
        }

        var teams = correction.Placements.ToDictionary(p => p.PlayerId, p => p.Team);
        var guestTeams = correction.Guests.ToDictionary(g => g.GuestId, g => g.Team);
        EnsureFits(
            [
                .. match.Participations.Where(p => p.Approved is not null).Select(p => (teams[p.PlayerId], p.Approved!.Value)),
                .. match.Guests.Where(g => g.Stats is not null).Select(g => (guestTeams[g.Id], g.Stats!.Value)),
            ],
            score);
    }

    private static List<(Team Team, StatLine Line)> Lines(
        Match match, Dictionary<Guid, StatLine>? players = null, Dictionary<Guid, StatLine>? guests = null)
    {
        var lines = new List<(Team, StatLine)>();
        foreach (var p in match.Participations)
        {
            if ((players is not null && players.TryGetValue(p.PlayerId, out var changed) ? changed : p.Approved) is { } line)
            {
                lines.Add((p.PlayedTeam!.Value, line));
            }
        }

        foreach (var g in match.Guests)
        {
            if ((guests is not null && guests.TryGetValue(g.Id, out var changed) ? changed : g.Stats) is { } line)
            {
                lines.Add((g.PlayedTeam!.Value, line));
            }
        }

        return lines;
    }

    private static void EnsureFits(IReadOnlyCollection<(Team Team, StatLine Line)> lines, MatchScore score)
    {
        var overflows = new List<StatOverflow>();
        foreach (var team in new[] { Team.A, Team.B })
        {
            var own = lines.Where(l => l.Team == team).ToList();
            Add(team, StatKind.Goals, own.Sum(l => l.Line.Goals) - score.Of(team));
            Add(team, StatKind.Assists, own.Sum(l => l.Line.Assists) - score.Of(team));
        }

        if (overflows.Count > 0)
        {
            throw StatsErrors.ExceedsScore(overflows);
        }

        void Add(Team team, StatKind kind, int excess)
        {
            if (excess > 0)
            {
                overflows.Add(new StatOverflow(team, kind, excess));
            }
        }
    }

    private static void EnsureOpen(Match match, bool windowOpen)
    {
        if (match.Status != MatchStatus.Completed)
        {
            throw StatsErrors.NotCompleted();
        }

        if (!windowOpen)
        {
            throw StatsErrors.WindowClosed();
        }

        if (!match.HasPlayedLineup)
        {
            throw StatsErrors.NoLineup();
        }
    }
}
