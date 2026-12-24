using System.Globalization;
using FluentValidation;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Availability;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Commands.Me;
using Halisaha.Application.Commands.Register;
using Halisaha.Application.Commands.Requests;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Administration;

/// <summary>
/// Takım dengelemeyi göstermek için hazır sahne (Dilim 28): <c>dotnet run --project src/Halisaha.Api -- seed-demo</c>. Dengeleme
/// kadroda en az iki üye ister ve +1'ler sayılmaz; tek hesapla gösterilemez. Komut 14 üyeli, dolu, 7'ye 7 bir karma maç kurar ve
/// organizatörün girişini yazar. HTTP sunucusu açılmaz.
/// <para>
/// Yalnızca Development'ta: hesapların parolası bu dosyada, yani herkesçe biliniyor. Satırlar veritabanına elle yazılmaz, uygulamanın
/// kendi komutlarıyla oluşur (kayıt, profil soruları, maç, başvuru, kabul): kurallar bir gün değişirse demo da onlara uyar ya da
/// burada hata verir. Tekrar çalıştırılabilir: hesaplar ve saha yeniden kullanılır, her seferinde yeni, dengelenmemiş bir maç açılır.
/// </para>
/// </summary>
internal static class SeedDemoCommandLine
{
    public const string Verb = "seed-demo";

    public const int Success = 0;

    /// <summary>Bir kural reddetti (ör. demo hesabının parolası değiştirilmiş).</summary>
    public const int Failed = 1;

    /// <summary>Ortam Development değil: veritabanına hiç gidilmedi.</summary>
    public const int NotDevelopment = 2;

    public const string Password = "halisaha-demo-1";
    public const string VenueName = "Demo Halı Saha";

    private const int TeamSize = 7;
    private const int StartHour = 21;
    private const string Province = "İstanbul";
    private const string District = "Kadıköy";

    /// <param name="Attributes">Hız, şut, pas, teknik, savunma: profil sorusunun cevabı, 1–4.</param>
    /// <param name="Goalkeeping">Yalnızca birinci ya da ikinci hattı kale olana sorulur.</param>
    internal sealed record DemoPlayer(
        string FirstName, string LastName, Position Position, PlayingSide Side, Position? Second,
        int[] Attributes, int? Goalkeeping, int Frequency, int TeamHistory, JerseyColor? Color, int? Number)
    {
        public string Email => $"{Ascii(FirstName)}@demo.halisaha.local";

        private static string Ascii(string name) =>
            string.Concat(name.ToLowerInvariant().Select(c => c switch { 'ş' => 's', 'ı' => 'i', 'ö' => 'o', 'ü' => 'u', 'ç' => 'c', 'ğ' => 'g', _ => c }));
    }

    /// <summary>
    /// İlki organizatör. Hatlar iki takıma da yeter (2 kaleci, 4 defans, 4 orta saha, 4 forvet), ama güçleri eşit değil: her hatta
    /// biri iyi, biri zayıf. Dengeleme bu yüzden yalnızca sayıyla değil, kimin nereye gittiğiyle ilgilenmek zorunda.
    /// </summary>
    internal static readonly IReadOnlyList<DemoPlayer> Players =
    [
        new("Ahmet", "Yılmaz", Position.Midfielder, PlayingSide.Center, Position.Defender, [3, 3, 4, 4, 3], null, 4, 3, JerseyColor.Yellow, 10),
        new("Mert", "Kaya", Position.Forward, PlayingSide.Center, Position.Midfielder, [4, 4, 3, 4, 1], null, 4, 3, JerseyColor.Red, 9),
        new("Emre", "Demir", Position.Goalkeeper, PlayingSide.Any, null, [2, 1, 3, 2, 3], 4, 3, 2, JerseyColor.Black, 1),
        new("Can", "Şahin", Position.Defender, PlayingSide.Left, Position.Midfielder, [4, 2, 3, 3, 4], null, 3, 2, JerseyColor.Blue, 3),
        new("Burak", "Çelik", Position.Forward, PlayingSide.Left, null, [4, 3, 2, 3, 1], null, 3, 1, JerseyColor.Orange, 11),
        new("Kerem", "Aydın", Position.Midfielder, PlayingSide.Right, Position.Forward, [3, 3, 3, 3, 2], null, 3, 2, JerseyColor.White, 8),
        new("Serkan", "Öztürk", Position.Defender, PlayingSide.Center, null, [2, 1, 2, 2, 4], null, 3, 1, JerseyColor.Green, 4),
        new("Deniz", "Arslan", Position.Defender, PlayingSide.Right, Position.Goalkeeper, [2, 1, 2, 1, 3], 2, 2, 1, JerseyColor.Turquoise, 2),
        new("Onur", "Doğan", Position.Midfielder, PlayingSide.Left, null, [2, 2, 2, 2, 2], null, 2, 1, JerseyColor.Purple, 6),
        new("Tolga", "Kılıç", Position.Forward, PlayingSide.Right, Position.Midfielder, [3, 2, 1, 2, 1], null, 2, 1, JerseyColor.Red, 7),
        new("Barış", "Aslan", Position.Goalkeeper, PlayingSide.Any, Position.Defender, [1, 1, 2, 1, 2], 2, 2, 1, JerseyColor.Yellow, 12),
        new("Hakan", "Koç", Position.Midfielder, PlayingSide.Center, Position.Defender, [1, 1, 2, 1, 2], null, 1, 1, JerseyColor.Blue, 5),
        new("Volkan", "Kurt", Position.Defender, PlayingSide.Any, null, [1, 1, 1, 1, 2], null, 1, 1, JerseyColor.White, 15),
        new("Yusuf", "Özkan", Position.Forward, PlayingSide.Any, Position.Defender, [2, 1, 1, 1, 1], null, 1, 1, null, null),
    ];

    public static async Task<int> RunAsync(IServiceProvider services, IHostEnvironment environment, TextWriter output)
    {
        if (!environment.IsDevelopment())
        {
            await output.WriteLineAsync(
                $"{Verb} runs only in Development (current environment: {environment.EnvironmentName}). Nothing was changed.");
            return NotDevelopment;
        }

        try
        {
            var districtId = await FindDistrictAsync(services);
            var memberIds = new List<Guid>();
            foreach (var player in Players)
            {
                memberIds.Add(await EnsureMemberAsync(services, player, districtId));
            }

            var venueId = await EnsureVenueAsync(services, districtId);
            var startsAt = TomorrowEvening(services.GetRequiredService<TimeProvider>().GetUtcNow());
            var matchId = await CreateFullMatchAsync(services, memberIds, venueId, startsAt);

            var local = TimeZoneInfo.ConvertTime(startsAt, AvailabilityClock.Zone);
            await output.WriteLineAsync($"Demo match is ready: {memberIds.Count} members, {TeamSize} v {TeamSize}, {local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}, {VenueName}.");
            await output.WriteLineAsync($"  Sign in : {Players[0].Email} / {Password}");
            await output.WriteLineAsync($"  Open    : /matches/{matchId}/manage");
            await output.WriteLineAsync("  The other members use the same password.");
            return Success;
        }
        catch (ValidationException exception)
        {
            await output.WriteLineAsync($"Demo was not completed: {string.Join(" ", exception.Errors.Select(e => e.ErrorMessage))}");
            return Failed;
        }
        catch (DomainException exception)
        {
            await output.WriteLineAsync($"Demo was not completed: {exception.Code} ({exception.Message})");
            return Failed;
        }
    }

    private static Task<int> FindDistrictAsync(IServiceProvider services) =>
        InScopeAsync<ILocationQueries, int>(services, async locations =>
        {
            var province = (await locations.ListProvincesAsync(CancellationToken.None)).SingleOrDefault(p => p.Name == Province);
            var districts = province is null ? null : await locations.ListDistrictsAsync(province.Id, CancellationToken.None);
            return districts?.SingleOrDefault(d => d.Name == District)?.Id
                ?? throw DomainException.NotFound("demo.no_locations", "Provinces are not loaded. Run 'dotnet ef database update' first.");
        });

    /// <summary>Hesap varsa parolasıyla bulunur, yoksa kaydedilir. Parolası değiştirilmiş hesap: kayıt 409 <c>auth.email_taken</c>.</summary>
    private static async Task<Guid> EnsureMemberAsync(IServiceProvider services, DemoPlayer player, int districtId)
    {
        var existing = await InScopeAsync<IIdentityService, CredentialVerificationResult>(
            services, identity => identity.VerifyCredentialsAsync(player.Email, Password));
        var userId = existing.Status == CredentialVerificationStatus.Succeeded
            ? existing.UserId
            : (await InScopeAsync<RegisterHandler, Application.Commands.AuthResult>(services, handler => handler.HandleAsync(
                new RegisterCommand(player.Email, Password, player.FirstName, player.LastName, PhoneNumber: null, player.Position, districtId, IsAdult: true),
                CancellationToken.None))).UserId;

        // Her koşuda yeniden: demo sırasında profili değiştirilen hesap eski gücüne döner.
        await InScopeAsync<SubmitAssessmentHandler, object?>(services, async handler =>
        {
            await handler.HandleAsync(
                new SubmitAssessmentCommand(userId, player.Position, player.Side, player.Second, AnswersOf(player)), CancellationToken.None);
            return null;
        });

        // Forma (Dilim 29); sonuncusu seçmemiş: baş harfli hâl de görünsün.
        await InScopeAsync<ChooseJerseyHandler, object?>(services, async handler =>
        {
            await handler.HandleAsync(new ChooseJerseyCommand(userId, player.Color, player.Number), CancellationToken.None);
            return null;
        });
        return userId;
    }

    private static Dictionary<AssessmentQuestion, int> AnswersOf(DemoPlayer player)
    {
        var answers = new Dictionary<AssessmentQuestion, int>
        {
            [AssessmentQuestion.Pace] = player.Attributes[0],
            [AssessmentQuestion.Shooting] = player.Attributes[1],
            [AssessmentQuestion.Passing] = player.Attributes[2],
            [AssessmentQuestion.Technique] = player.Attributes[3],
            [AssessmentQuestion.Defending] = player.Attributes[4],
            [AssessmentQuestion.Frequency] = player.Frequency,
            [AssessmentQuestion.TeamHistory] = player.TeamHistory,
        };
        if (player.Goalkeeping is { } goalkeeping)
        {
            answers[AssessmentQuestion.Goalkeeping] = goalkeeping;
        }

        return answers;
    }

    /// <summary>
    /// Saha doğrudan depoyla: <c>CreateVenueHandler</c> "Admin … created venue" diye işlem kaydı düşer, burada admin yok.
    /// </summary>
    private static async Task<int> EnsureVenueAsync(IServiceProvider services, int districtId)
    {
        var venues = await InScopeAsync<IVenueQueries, IReadOnlyList<VenueResult>>(
            services, queries => queries.ListActiveAsync(districtId, CancellationToken.None));
        if (venues.FirstOrDefault(v => v.Name == VenueName) is { } existing)
        {
            return existing.Id;
        }

        var venue = new Venue(VenueName, "Demo Sokak 1", 40.9819, 29.0576, districtId);
        await using var scope = services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IVenueRepository>();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            repository.Add(venue);
            return Task.CompletedTask;
        }, CancellationToken.None);
        return venue.Id;
    }

    /// <summary>Organizatör maçı açar (kendisi kadroda), öbürleri başvurur, organizatör kabul eder.</summary>
    private static async Task<Guid> CreateFullMatchAsync(IServiceProvider services, List<Guid> memberIds, int venueId, DateTimeOffset startsAt)
    {
        var organizerId = memberIds[0];
        var matchId = await InScopeAsync<CreateMatchHandler, Guid>(services, handler => handler.HandleAsync(
            new CreateMatchCommand(organizerId, venueId, MatchType.Mixed, startsAt, TeamSize, ExternalPlayerCount: 0, "Demo maçı"), CancellationToken.None));

        foreach (var playerId in memberIds.Skip(1))
        {
            var requestId = await InScopeAsync<ApplyToMatchHandler, Guid>(
                services, handler => handler.HandleAsync(new ApplyToMatchCommand(playerId, matchId), CancellationToken.None));
            await InScopeAsync<AcceptRequestHandler, object?>(services, async handler =>
            {
                await handler.HandleAsync(new RespondToRequestCommand(organizerId, matchId, requestId), CancellationToken.None);
                return null;
            });
        }

        return matchId;
    }

    /// <summary>Yarın 21:00, Türkiye saatiyle: komut ne zaman çalışırsa çalışsın maç başlamamış olur.</summary>
    private static DateTimeOffset TomorrowEvening(DateTimeOffset now)
    {
        var local = AvailabilityClock.Today(now).AddDays(1).ToDateTime(new TimeOnly(StartHour, 0));
        return new DateTimeOffset(local, AvailabilityClock.Zone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>Her adım kendi scope'unda, tıpkı ayrı bir HTTP isteği gibi: maç kilidi, önceden izlenen varlık yokken alınmalı.</summary>
    private static async Task<TResult> InScopeAsync<TService, TResult>(IServiceProvider services, Func<TService, Task<TResult>> run)
        where TService : notnull
    {
        await using var scope = services.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<TService>());
    }
}
