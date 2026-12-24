using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Availability;
using Halisaha.Application.Commands.Chat;
using Halisaha.Application.Commands.Friends;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Commands.Mvp;
using Halisaha.Application.Commands.Notifications;
using Halisaha.Application.Commands.Ratings;
using Halisaha.Application.Commands.Requests;
using Halisaha.Application.Commands.Stats;
using Halisaha.Application.Queries.Friends;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Queries.Requests;
using Halisaha.Application.Queries.Stats;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Administration;

/// <summary>
/// Demo hesaplarının geçmişi ve önümüzdeki maçları (Dilim 31): arkadaşlıklar, beş haftada oynanmış maçlar (skor, gol, asist, puan,
/// maçın oyuncusu), dün oynanmış ve onay bekleyen bir maç, eksik oyuncu arayan maçlar, müsait oyuncular. Hepsi uygulamanın kendi
/// komutlarıyla ve <see cref="DemoClock"/> geri alınarak: satır elle yazılmaz, bir kural değişirse demo da ona uyar ya da hata verir.
/// Sayılar sabit bir tohumdan: her kurulumda aynı hikâye. Gerçek kişi ya da ölçüm değildir, uygulamada yalnızca demo hesaplarında durur.
/// </summary>
internal sealed class DemoStory(IServiceProvider services, DemoClock clock, IReadOnlyDictionary<string, Guid> ids, int districtId, int venueId, int secondVenueId, int neighbourVenueId)
{
    private const int Seed = 1907;
    private const int TeamSize = 7;

    /// <param name="DaysAgo">Kaç gün önce, Türkiye saatiyle <paramref name="Hour"/>'da.</param>
    /// <param name="Players">Katılma sırası; ilki organizatör. 14'ten azsa kalanı +1.</param>
    /// <param name="Absent">Gelmeyen (varsa).</param>
    /// <param name="Weekly">Her hafta tekrarlanıyor (Dilim 35): yenisi demo kurulurken açılır.</param>
    private sealed record Played(int DaysAgo, int Hour, int ScoreA, int ScoreB, string[] Players, string? Absent = null, string[]? Guests = null, bool Weekly = false);

    // Her hafta başka bir sıra ve başka bir organizatör: takımlar da her maçta başka kurulur (dengelemenin "çeşitlilik" ölçütü bunu görür).
    private static readonly IReadOnlyList<Played> History =
    [
        new(35, 21, 5, 4, ["Ahmet", "Mert", "Emre", "Can", "Burak", "Kerem", "Serkan", "Deniz", "Onur", "Tolga", "Barış", "Hakan", "Volkan", "Yusuf"], "Volkan"),
        new(28, 20, 3, 6, ["Mert", "Barış", "Kerem", "Ahmet", "Yusuf", "Serkan", "Emre", "Tolga", "Can", "Hakan", "Deniz", "Burak", "Onur"], Guests: ["Eren Er"]),
        new(21, 21, 4, 4, ["Ahmet", "Burak", "Deniz", "Onur", "Emre", "Mert", "Hakan", "Can", "Barış", "Yusuf", "Kerem", "Tolga"], Guests: ["Okan Su", "Efe Taş"]),
        new(14, 22, 7, 3, ["Kerem", "Emre", "Tolga", "Serkan", "Ahmet", "Can", "Volkan", "Mert", "Yusuf", "Barış", "Burak", "Onur", "Hakan", "Deniz"], "Yusuf", Weekly: true),
        new(7, 21, 2, 3, ["Ahmet", "Serkan", "Barış", "Mert", "Hakan", "Burak", "Can", "Kerem", "Emre", "Deniz", "Tolga", "Volkan", "Onur", "Yusuf"]),
    ];

    /// <summary>Dün oynandı: skoru girildi, oyuncular yazdı, Ahmet henüz onaylamadı ("Hepsi doğru"yu göstermek için).</summary>
    private static readonly Played Yesterday =
        new(1, 20, 5, 3, ["Ahmet", "Mert", "Barış", "Can", "Burak", "Serkan", "Emre", "Kerem", "Deniz", "Onur", "Tolga", "Hakan", "Volkan"], Guests: ["Eren Er"], Weekly: true);

    private static readonly (string, string)[] Friends =
    [
        ("Ahmet", "Mert"), ("Ahmet", "Emre"), ("Ahmet", "Can"), ("Ahmet", "Kerem"), ("Ahmet", "Burak"), ("Ahmet", "Serkan"),
        ("Mert", "Can"), ("Mert", "Burak"), ("Emre", "Barış"), ("Kerem", "Onur"),
    ];

    private readonly Random _random = new(Seed);

    /// <returns>Yarın akşam için dolu, dengelenmemiş maç: her koşuda yenisi.</returns>
    public async Task<Guid> TellAsync(DateTimeOffset now, DateTimeOffset fullMatchAt)
    {
        // Bir kez: geçmişi olan bir veritabanında yalnızca eksik olan "önümüzdeki" maçlar yenilenir.
        var firstRun = (await RunAsync<GetMyStatsHandler, MyStatsResult>(h => h.HandleAsync(new GetMyStatsQuery(ids["Ahmet"], null), default))).Totals.Matches == 0;
        if (firstRun)
        {
            await MakeFriendsAsync(now.AddDays(-40));
            foreach (var match in History)
            {
                await PlayAsync(match, now, finished: true);
            }

            await PlayAsync(Yesterday, now, finished: false);
        }

        // Kadrolar dün akşam kurulmuş olur, onların bildirimleri okunmuştur: zilde yalnızca dünkü maçın onayı ve bugünün haberleri kalır.
        clock.Set(AtHour(now, -1, 19));
        var fullMatch = await OpenAsync([.. SeedDemoCommandLine.Players.Select(p => p.FirstName)], venueId, fullMatchAt, MatchType.Mixed, TeamSize, [], SeedDemoCommandLine.FullMatchDescription);
        var needsPlayers = await OpenUpcomingAsync(now);
        clock.Reset();
        foreach (var id in ids.Values)
        {
            await DoAsync<MarkNotificationsReadHandler>(h => h.HandleAsync(new MarkNotificationsReadCommand(id, AtHour(now, -1, 22)), default));
        }

        await TellTodaysNewsAsync(needsPlayers, firstRun);
        if (firstRun)
        {
            await OpenWeeklyAsync();
        }

        await MakeAvailableAsync(now);
        await TalkAsync(now, fullMatch, firstRun);
        clock.Reset();
        return fullMatch;
    }

    /// <summary>
    /// Haftalık maçların yenisi (Dilim 35): Ahmet'inkinde yarısı cevap vermiş, Kerem'inki Ahmet'e "bu hafta var mısın?" diye sormuş.
    /// </summary>
    private async Task OpenWeeklyAsync()
    {
        await RunAsync<OpenWeeklyMatchesHandler, int>(h => h.HandleAsync(default));
        foreach (var player in new[] { "Mert", "Can", "Burak", "Serkan", "Kerem", "Deniz" })
        {
            var asked = (await RunAsync<ListMyInvitationsHandler, IReadOnlyList<MyRequestResult>>(h => h.HandleAsync(new ListMyInvitationsQuery(ids[player]), default)))
                .Single(i => i.IsWeekly && i.OrganizerDisplayName == "Ahmet Y.");
            var answer = new RespondToRequestCommand(ids[player], asked.MatchId, asked.RequestId);
            await (player == "Deniz"
                ? DoAsync<RejectRequestHandler>(h => h.HandleAsync(answer, default))
                : DoAsync<AcceptRequestHandler>(h => h.HandleAsync(answer, default)));
        }
    }

    // ---- Sohbet (Dilim 32) ----

    /// <summary>Dolu maçın kadrosu konuşur (Ahmet son ikisini okumamış); ilk kurulumda Mert ve Kerem Ahmet'e de yazar.</summary>
    private async Task TalkAsync(DateTimeOffset now, Guid fullMatch, bool firstRun)
    {
        await SayAsync("Ahmet", "20:45'te sahada olalım, takımları orada bölüşürüz.", 50);
        await SayAsync("Mert", "Tamam. Topu ben getiriyorum.", 42);
        await SayAsync("Can", "Yeleklerin yarısı bende, kalanı kimde?", 35);
        if (firstRun)
        {
            await WriteAsync("Ahmet", "Kerem", "Kaleci buldun mu?", 30);
            await WriteAsync("Kerem", "Ahmet", "Buldum. Seni de davet ettim, bakarsın.", 25);
            await WriteAsync("Mert", "Ahmet", "Dünkü golleri yazdım, onaylar mısın?", 15);
        }

        async Task SayAsync(string from, string text, int minutesAgo)
        {
            clock.Set(now.AddMinutes(-minutesAgo));
            await RunAsync<SendMatchMessageHandler, Guid>(h => h.HandleAsync(new SendMatchMessageCommand(ids[from], fullMatch, text), default));
        }

        async Task WriteAsync(string from, string to, string text, int minutesAgo)
        {
            clock.Set(now.AddMinutes(-minutesAgo));
            await RunAsync<SendDirectMessageHandler, Guid>(h => h.HandleAsync(new SendDirectMessageCommand(ids[from], ids[to], text), default));
        }
    }

    // ---- Arkadaşlar ----

    private async Task MakeFriendsAsync(DateTimeOffset at)
    {
        clock.Set(at);
        foreach (var (from, to) in Friends)
        {
            var requestId = await RequestFriendAsync(from, to);
            await DoAsync<RespondToFriendRequestHandler>(h => h.HandleAsync(new RespondToFriendRequestCommand(ids[to], requestId, Accept: true), default));
        }
    }

    private async Task<Guid> RequestFriendAsync(string from, string to)
    {
        var me = await RunAsync<GetMeHandler, MeResult>(h => h.HandleAsync(new GetMeQuery(ids[to]), default));
        var sent = await RunAsync<SendFriendRequestHandler, SendFriendRequestResult>(
            h => h.HandleAsync(new SendFriendRequestCommand(ids[from], me.Profile!.PlayerCode), default));
        return sent.RequestId ?? throw new InvalidOperationException($"{from} and {to} are already friends.");
    }

    // ---- Oynanmış maçlar ----

    private async Task PlayAsync(Played played, DateTimeOffset now, bool finished)
    {
        var startsAt = AtHour(now, -played.DaysAgo, played.Hour);
        var organizer = ids[played.Players[0]];
        clock.Set(startsAt.AddDays(-3));
        // Dünkü maç komşu ilçede: haftalık devamı "Yakın ilçelerden" bölümüne düşer, Kadıköy'ün kısa listesini doldurup bölümü kapatmaz.
        var venue = finished ? venueId : neighbourVenueId;
        var matchId = await OpenAsync(played.Players, venue, startsAt, MatchType.Mixed, TeamSize, played.Guests ?? [], description: null);

        if (played.Weekly)
        {
            await DoAsync<SetWeeklyHandler>(h => h.HandleAsync(new SetWeeklyCommand(organizer, matchId, Enabled: true), default));
        }

        clock.Set(startsAt.AddMinutes(75));
        await DoAsync<CompleteMatchHandler>(h => h.HandleAsync(
            new CompleteMatchCommand(organizer, matchId, new ScoreInput(played.ScoreA, played.ScoreB)), default));
        await DoAsync<RecordAttendanceHandler>(h => h.HandleAsync(new RecordAttendanceCommand(organizer, matchId,
            [.. played.Players.Skip(1).Select(p => new AttendanceEntry(ids[p], p == played.Absent ? Attendance.Absent : Attendance.Present))]), default));

        clock.Set(startsAt.AddHours(3));
        await WriteGoalsAsync(played, matchId, approve: finished);
        if (finished)
        {
            await RateAsync(played, matchId);
        }
    }

    /// <summary>
    /// Gollerin sahipleri: takımın golü kadar, forvete daha çok, kaleciye hiç. Asist başka birinin; her golün asisti yok. Onaylı maçta
    /// +1'in payını organizatör yazar.
    /// </summary>
    private async Task WriteGoalsAsync(Played played, Guid matchId, bool approve)
    {
        var organizer = ids[played.Players[0]];
        var sheet = (await RunAsync<GetMatchStatsHandler, MatchStatsResult>(h => h.HandleAsync(new GetMatchStatsQuery(organizer, matchId), default))).Approvals!;
        var goals = new Dictionary<Guid, int>();
        var assists = new Dictionary<Guid, int>();
        foreach (var (team, score) in new[] { (Team.A, played.ScoreA), (Team.B, played.ScoreB) })
        {
            var members = sheet.Players.Where(p => p.Team == team).Select(p => (Id: p.PlayerId, Weight: WeightOf(p.PlayerId)))
                .Concat(sheet.Guests.Where(g => g.Team == team).Select(g => (Id: g.GuestId, Weight: 2)))
                .OrderBy(m => NameOf(m.Id), StringComparer.Ordinal).ToList(); // Id sırası her kurulumda başka
            for (var i = 0; i < score; i++)
            {
                // Her maçta bir golün sahibi belli olmayabilir (kendi kalesine, hatırlanmayan): son golü bazen kimse yazmaz.
                if (i == score - 1 && _random.Next(3) == 0)
                {
                    continue;
                }

                var scorer = Pick(members);
                goals[scorer] = goals.GetValueOrDefault(scorer) + 1;
                if (_random.Next(4) != 0)
                {
                    var helper = Pick([.. members.Where(m => m.Id != scorer)]);
                    assists[helper] = assists.GetValueOrDefault(helper) + 1;
                }
            }
        }

        foreach (var player in sheet.Players)
        {
            await DoAsync<DeclareStatsHandler>(h => h.HandleAsync(new DeclareStatsCommand(player.PlayerId, matchId, Of(player.PlayerId)), default));
        }

        if (approve)
        {
            await DoAsync<ApproveStatsHandler>(h => h.HandleAsync(new ApproveStatsCommand(organizer, matchId,
                [.. sheet.Players.Select(p => new ApprovalInput(p.PlayerId, Of(p.PlayerId), Of(p.PlayerId)))],
                [.. sheet.Guests.Select(g => new GuestStatInput(g.GuestId, Of(g.GuestId)))]), default));
        }

        StatInput Of(Guid id) => new(goals.GetValueOrDefault(id), assists.GetValueOrDefault(id));
    }

    private int WeightOf(Guid playerId) => PlayerOf(playerId).Position switch
    {
        Position.Forward => 6,
        Position.Midfielder => 3,
        Position.Defender => 1,
        _ => 0,
    };

    private Guid Pick(IReadOnlyList<(Guid Id, int Weight)> members)
    {
        var ticket = _random.Next(members.Sum(m => m.Weight));
        foreach (var (id, weight) in members)
        {
            ticket -= weight;
            if (ticket < 0)
            {
                return id;
            }
        }

        throw new InvalidOperationException("Nobody can score.");
    }

    /// <summary>Herkes takımındaki birkaç kişiyi puanlar (seviyesine yakın) ve maçın oyuncusuna oy verir: en çok gol atana daha çok.</summary>
    private async Task RateAsync(Played played, Guid matchId)
    {
        var present = played.Players.Where(p => p != played.Absent).ToList();
        foreach (var rater in present)
        {
            var sheet = await RunAsync<GetRatingSheetHandler, RatingSheetResult>(h => h.HandleAsync(new GetRatingSheetQuery(ids[rater], matchId), default));
            foreach (var mate in sheet.Players.OrderBy(p => NameOf(p.PlayerId), StringComparer.Ordinal).Take(4))
            {
                var score = Near(PlayerOf(mate.PlayerId).Strength);
                await DoAsync<RatePlayerHandler>(h => h.HandleAsync(new RatePlayerCommand(ids[rater], matchId, mate.PlayerId, score,
                    [.. (mate.Attributes ?? []).Select(a => new AttributeRatingEntry(a, Near(score), Changed: true))]), default));
            }
        }

        var scorers = (await RunAsync<GetMatchStatsHandler, MatchStatsResult>(h => h.HandleAsync(new GetMatchStatsQuery(ids[present[0]], matchId), default)))
            .Scorers.Where(s => !s.IsGuest).Select(s => s.DisplayName).ToList();
        foreach (var voter in present)
        {
            var candidates = (await RunAsync<GetRatingSheetHandler, RatingSheetResult>(h => h.HandleAsync(new GetRatingSheetQuery(ids[voter], matchId), default)))
                .Mvp!.Candidates.Where(c => c.PlayerId is not null).OrderBy(c => c.DisplayName, StringComparer.Ordinal).ToList();
            var favourite = scorers.Take(2).Select(name => candidates.FirstOrDefault(c => c.DisplayName == name)).FirstOrDefault(c => c is not null);
            var choice = favourite is not null && _random.Next(3) != 0 ? favourite : candidates[_random.Next(candidates.Count)];
            await DoAsync<VoteMvpHandler>(h => h.HandleAsync(new VoteMvpCommand(ids[voter], matchId, choice.PlayerId, null), default));
        }
    }

    private int Near(int value) => Math.Clamp(value + _random.Next(-1, 2), MatchRules.MinScore, MatchRules.MaxScore);

    // ---- Önümüzdeki maçlar ----

    /// <returns>Ahmet'in eksik maçı, bu koşuda açıldıysa.</returns>
    private async Task<Guid?> OpenUpcomingAsync(DateTimeOffset now)
    {
        await OpenOnceAsync(["Mert", "Emre", "Can", "Kerem", "Serkan", "Onur", "Hakan", "Burak"], venueId, AtHour(now, 1, 20), MatchType.Mixed, 7, ["Eren Er", "Okan Su"], "Üç kişi eksik, top bizde.", 350);
        // Dilim 34: "bugün" çipi ve kartı için birkaç saat sonra (gece kurulan demoda yarına düşer); ve komşu ilçede bir maç.
        await OpenOnceAsync(["Burak", "Volkan", "Deniz", "Yusuf"], secondVenueId, NextHour(now.AddHours(2)), MatchType.WithOpponent, 6, [], "Rakip hazır, iki kişi arıyoruz.", 300);
        await OpenOnceAsync(["Barış", "Tolga", "Onur", "Yusuf"], neighbourVenueId, AtHour(now, 2, 21), MatchType.Mixed, 6, [], "Yeni saha, herkese açık.", 275);
        await OpenOnceAsync(["Kerem", "Mert", "Onur", "Barış", "Can", "Tolga", "Hakan", "Emre"], venueId, AtHour(now, 3, 21), MatchType.Mixed, 7, ["Efe Taş"], null);

        return await OpenOnceAsync(["Ahmet", "Mert", "Can", "Serkan", "Emre", "Kerem"], secondVenueId, AtHour(now, 4, 20), MatchType.Mixed, 6, ["Eren Er"], "Kaleci ve forvet lazım.", 350);
    }

    /// <summary>Ahmet'in cevap bekleyenleri: maçına iki başvuru, Kerem'den davet, Tolga'dan arkadaşlık isteği.</summary>
    private async Task TellTodaysNewsAsync(Guid? needsPlayers, bool firstRun)
    {
        if (needsPlayers is { } own)
        {
            foreach (var applicant in new[] { "Cem", "Umut" })
            {
                await RunAsync<ApplyToMatchHandler, Guid>(h => h.HandleAsync(new ApplyToMatchCommand(ids[applicant], own), default));
            }
        }

        var kerems = await UpcomingOfAsync("Kerem");
        var invitations = await RunAsync<ListMyInvitationsHandler, IReadOnlyList<MyRequestResult>>(h => h.HandleAsync(new ListMyInvitationsQuery(ids["Ahmet"]), default));
        if (kerems is { } match && invitations.Count == 0)
        {
            await RunAsync<InviteToMatchHandler, Guid>(h => h.HandleAsync(new InviteToMatchCommand(ids["Kerem"], match, ids["Ahmet"], null), default));
        }

        if (firstRun)
        {
            await RequestFriendAsync("Tolga", "Ahmet");
        }
    }

    /// <summary>Organizatörün önümüzde açık bir maçı varsa yenisi açılmaz (komut tekrar çalışınca liste şişmesin).</summary>
    private async Task<Guid?> OpenOnceAsync(
        string[] players, int venue, DateTimeOffset startsAt, MatchType type, int teamSize, string[] guests, string? description, int? price = null) =>
        await UpcomingOfAsync(players[0]) is null ? await OpenAsync(players, venue, startsAt, type, teamSize, guests, description, price) : null;

    private async Task<Guid?> UpcomingOfAsync(string organizer) =>
        (await RunAsync<ListMyMatchesHandler, MyMatchesResult>(h => h.HandleAsync(new ListMyMatchesQuery(ids[organizer], MyMatchesWhen.Upcoming, 1, 50), default)))
            .Items.FirstOrDefault(m => m.Kind == MyMatchKind.Organizer && m.State == MatchState.Open)?.MatchId;

    private async Task MakeAvailableAsync(DateTimeOffset now)
    {
        var today = AvailabilityClock.Today(now);
        foreach (var (name, position) in new[] { ("Selim", PositionSet.Goalkeeper), ("Kaan", PositionSet.Forward), ("Cem", PositionSet.Any) })
        {
            await DoAsync<SetAvailabilityHandler>(h => h.HandleAsync(new SetAvailabilityCommand(
                ids[name], [today.AddDays(1), today.AddDays(2), today.AddDays(3), today.AddDays(4)], [AvailabilitySlots.Evening, AvailabilitySlots.Night],
                [position], [districtId], AvailabilityVisibility.Everyone, Repeats: false), default));
        }
    }

    // ---- Ortak ----

    /// <summary>İlki açar; öbürleri başvurur, organizatör kabul eder.</summary>
    internal async Task<Guid> OpenAsync(
        IReadOnlyList<string> players, int venue, DateTimeOffset startsAt, MatchType type, int teamSize, IReadOnlyList<string> guests, string? description,
        int? price = null)
    {
        var organizer = ids[players[0]];
        var matchId = await RunAsync<CreateMatchHandler, Guid>(h => h.HandleAsync(
            new CreateMatchCommand(organizer, venue, type, startsAt, teamSize, guests.Count, description, [.. guests.Select(g => new GuestInput(null, g, null))], price), default));
        foreach (var player in players.Skip(1))
        {
            // Bir dakika arayla: aynı anda katılanların sırası (takım ve yer) Id'ye kalır, her kurulumda başka çıkardı.
            clock.Set(clock.GetUtcNow().AddMinutes(1));
            var requestId = await RunAsync<ApplyToMatchHandler, Guid>(h => h.HandleAsync(new ApplyToMatchCommand(ids[player], matchId), default));
            await DoAsync<AcceptRequestHandler>(h => h.HandleAsync(new RespondToRequestCommand(organizer, matchId, requestId), default));
        }

        return matchId;
    }

    /// <summary>+1'ler boş döner: bir takımda en çok bir ikisi var, girdikleri sırayla kalırlar.</summary>
    private string NameOf(Guid id) => ids.FirstOrDefault(x => x.Value == id).Key ?? string.Empty;

    private SeedDemoCommandLine.DemoPlayer PlayerOf(Guid id)
    {
        var name = ids.Single(x => x.Value == id).Key;
        return SeedDemoCommandLine.Everyone.Single(p => p.FirstName == name);
    }

    /// <summary>Bugünden <paramref name="days"/> gün sonra (eksi: önce), Türkiye saatiyle.</summary>
    internal static DateTimeOffset AtHour(DateTimeOffset now, int days, int hour)
    {
        var local = AvailabilityClock.Today(now).AddDays(days).ToDateTime(new TimeOnly(hour, 0));
        return new DateTimeOffset(local, AvailabilityClock.Zone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>Tam saate yukarı yuvarlar: 18:20 → 19:00.</summary>
    private static DateTimeOffset NextHour(DateTimeOffset at) =>
        new DateTimeOffset(at.Year, at.Month, at.Day, at.Hour, 0, 0, at.Offset).AddHours(1).ToUniversalTime();

    // Her adım kendi scope'unda, ayrı bir HTTP isteği gibi: maç kilidi, önceden izlenen varlık yokken alınmalı.
    private async Task<TResult> RunAsync<TService, TResult>(Func<TService, Task<TResult>> run)
        where TService : notnull
    {
        await using var scope = services.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private async Task DoAsync<TService>(Func<TService, Task> run)
        where TService : notnull
    {
        await using var scope = services.CreateAsyncScope();
        await run(scope.ServiceProvider.GetRequiredService<TService>());
    }
}
