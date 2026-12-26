using Halisaha.Application.Abstractions.Email;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Infrastructure.Authentication;
using Halisaha.Infrastructure.Authentication.RefreshTokens;
using Halisaha.Infrastructure.Identity;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Persistence.Queries;
using Halisaha.Infrastructure.Persistence.Repositories;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Infrastructure servislerini kaydeder. Connection string'in ve JWT ayarlarının nereden geldiğini çağıran bilir
    /// (Api: configuration, testler: Testcontainers ve kendi test anahtarları); Infrastructure yalnızca onlarla ne
    /// yapılacağını bilir. Oturum ayarı verilmezse varsayılanlar (<see cref="RefreshTokenOptions"/>) geçerlidir.
    /// </summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string connectionString,
        Action<JwtOptions> configureJwt,
        Action<RefreshTokenOptions>? configureRefreshTokens = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(configureJwt);

        // Scoped (varsayılan) bilinçli: Register'da UserManager ile UnitOfWork aynı context örneğini paylaşmalı.
        // EnableRetryOnFailure eklenmez: retry stratejisi ExecuteInTransactionAsync'in açtığı transaction'larla çalışmaz.
        services.AddDbContext<HalisahaDbContext>(options => options.UseNpgsql(connectionString).UseHalisahaSeeding());

        // Context ile aynı ömür: UnitOfWork, request scope'undaki context'in transaction'ını yönetir.
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IPlayerProfileRepository, PlayerProfileRepository>();
        services.AddScoped<ILocationQueries, LocationQueries>();
        services.AddScoped<IUserQueries, UserQueries>();
        services.AddScoped<IContactSettingsStore, ContactSettingsStore>();
        services.AddScoped<IAccountStore, AccountStore>();
        services.AddScoped<IAccountDeletionQueries, AccountDeletionQueries>();
        services.AddScoped<IVenueRepository, VenueRepository>();
        services.AddScoped<IVenueQueries, VenueQueries>();
        services.AddScoped<IVenueSuggestionStore, VenueSuggestionStore>();
        services.AddScoped<IAdminActionLog, AdminActionLog>();
        services.AddScoped<IAdminQueries, AdminQueries>();
        services.AddScoped<IMatchQueries, MatchQueries>();
        services.AddScoped<IMatchScheduleQueries, MatchScheduleQueries>();
        services.AddScoped<IMatchRequestQueries, MatchRequestQueries>();
        services.AddScoped<IMatchRepository, MatchRepository>();
        services.AddScoped<IMatchRequestRepository, MatchRequestRepository>();
        services.AddScoped<IRatingRepository, RatingRepository>();
        services.AddScoped<IMvpVoteRepository, MvpVoteRepository>();
        services.AddScoped<IPlayerStatsQueries, PlayerStatsQueries>();
        services.AddScoped<IStatsQueries, StatsQueries>();
        services.AddScoped<IChatStore, ChatStore>();
        services.AddScoped<IBalanceProfileQueries, BalanceProfileQueries>();
        services.AddScoped<ITeammateQueries, TeammateQueries>();
        services.AddScoped<SuggestionQueries>();
        services.AddScoped<ISuggestionQueries>(sp => sp.GetRequiredService<SuggestionQueries>());
        services.AddScoped<IPoolQueries, PoolQueries>();
        services.AddScoped<IMyMatchQueries, MyMatchQueries>();
        services.AddScoped<INotificationStore, NotificationStore>();
        services.AddScoped<IFriendRepository, FriendRepository>();
        services.AddScoped<IFriendQueries, FriendQueries>();
        services.AddScoped<ISquadRepository, SquadRepository>();
        services.AddScoped<ISquadQueries, SquadQueries>();
        services.AddScoped<IOpponentRepository, OpponentRepository>();
        services.AddScoped<IOpponentQueries, OpponentQueries>();
        services.AddScoped<IReportStore, ReportStore>();
        services.AddScoped<ISuspensionStore, SuspensionStore>();
        services.AddScoped<IAvailabilityRepository, AvailabilityRepository>();
        services.AddSingleton<Halisaha.Application.Abstractions.Friends.IFriendLinkTokens, Friends.FriendLinkTokens>();
        services.AddSingleton<Halisaha.Application.Abstractions.Squads.ISquadLinkTokens, Friends.SquadLinkTokens>();

        // AddIdentity değil AddIdentityCore: cookie kimlik doğrulaması eklemez (JWT kullanılır). AddEntityFrameworkStores
        // store'u scoped kaydeder ve DI'daki HalisahaDbContext'i verir: UserManager'ın yazmaları UnitOfWork'ün
        // transaction'ına katılır.
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                // Normal durumda düzgün DuplicateEmail sonucu; yarıştaki garantiyi EmailIndex (unique) verir.
                options.User.RequireUniqueEmail = true;

                // C3: en az 8 karakter, en az bir rakam ve bir küçük harf. Politika yalnızca burada yaşar.
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;

                // L4: 5 başarısız deneme -> 5 dk kilit. Varsayılanla aynı değerler, ama açıkça yazılır: karar
                // burada okunur ve bir paket güncellemesi varsayılanı değiştirse bile davranış değişmez.
                // 5. yanlış deneme kilidi koyar ve kendisi de 429 alır (Identity sayacı sıfırlar, LockoutEnd yazar).
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);

                // Login akışı bu üçünün kapalı olmasına dayanır. Biri açılırsa SignInManager parolayı kontrol
                // etmeden NotAllowed döner; IdentityService bunu 500'e çevirir. Açmak bilinçli bir tasarım işidir:
                // NotAllowed parola doğrulanmadan önce dönerse hesabın varlığını ele verir (Karar 11).
                options.SignIn.RequireConfirmedEmail = false;
                options.SignIn.RequireConfirmedPhoneNumber = false;
                options.SignIn.RequireConfirmedAccount = false;

                // Dilim 23a: parola sıfırlama token'ı kendi sağlayıcımızdan (30 dk, TimeProvider'lı).
                options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.ProviderName;
            })
            // Dilim 6: tek rol Admin (Roles.Admin). Player rolü yok, oyuncu = PlayerProfile sahibi (Karar 2). Rol
            // tabloları şemada zaten var (IdentityDbContext, Karar 10): migration gerekmez. AddRoles store'lardan
            // ÖNCE çağrılmalı: AddEntityFrameworkStores rol store'unu yalnızca rol tipi o an kayıtlıysa ekler. Sıra
            // ters olursa IRoleStore hiç kaydedilmez ve DI doğrulaması uygulamayı açılışta durdurur (2 Aralık'ta
            // sabotajla ölçüldü: "Unable to resolve IRoleStore<IdentityRole<Guid>>").
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<HalisahaDbContext>()
            // Yalnızca CheckPasswordSignInAsync kullanılır (kilit kontrolü, sayaç, eşzamanlılıkta reddetme);
            // SignInAsync/cookie kullanılmaz. Microsoft'un davranışını kopyalamak yerine kendisi (L4).
            .AddSignInManager()
            .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.ProviderName);
        services.AddScoped<IIdentityService, IdentityService>();

        // Token'ları şifreleyen anahtarlar (Dilim 23a). Uygulama adı sabit: anahtar deposu aynı kalsın (kurulum klasörü değişse de).
        // Anahtarların yerini uygulama söyler (Api: DataProtection:KeysPath, Dilim 28); söylemezse .NET'in varsayılanı.
        services.AddDataProtection().SetApplicationName("Halisaha");
        // Aynı adrese dakikada bir sıfırlama maili: bu sürecin belleğinde.
        services.AddSingleton<IPasswordResetThrottle, PasswordResetThrottle>();

        // SignInManager'ın constructor'ı IAuthenticationSchemeProvider ister (2FA "beni hatırla" şeması var mı
        // diye bakar). Kaydı burada: Infrastructure kendi bağımlılığını kendisi kurar, testler üretimle aynı DI'ı
        // kullanır. Şema eklemez; JwtBearer şemasını ve varsayılanı Api (composition root) ekler. Tekrar
        // çağrılabilir (TryAdd), Api'deki AddAuthentication(...) ile çakışmaz.
        services.AddAuthentication();

        // JWT (Karar 11, L6). ValidateOnStart: host altında ayar bozuksa uygulama açılmaz; aksi halde hata ilk
        // login'de (kısa anahtar: IDX10720) ya da her doğrulamada (anahtar yok: herkes 401) ortaya çıkardı.
        // Host dışında validator, IOptions<JwtOptions>.Value'ya ilk erişimde çalışır.
        services.AddOptions<JwtOptions>().Configure(configureJwt).ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        // Singleton: durum taşımaz; bağımlılıkları (IOptions, TimeProvider) da singleton.
        services.AddSingleton<ITokenService, JwtTokenService>();

        // Oturumlar (Dilim 11). Store scoped: request scope'undaki context'e ve UnitOfWork'ün transaction'ına katılır.
        // Ayar JWT'deki gibi açılışta doğrulanır: 0 gün her yenilemeyi reddeder, çok büyük değer bitmeyen oturumdur.
        services.AddOptions<RefreshTokenOptions>()
            .Configure(options => configureRefreshTokens?.Invoke(options))
            .Validate(
                options => options.SessionLifetimeDays is >= RefreshTokenOptions.MinSessionLifetimeDays and <= RefreshTokenOptions.MaxSessionLifetimeDays,
                $"{RefreshTokenOptions.SectionName}:SessionLifetimeDays must be between {RefreshTokenOptions.MinSessionLifetimeDays} and {RefreshTokenOptions.MaxSessionLifetimeDays}.")
            .ValidateOnStart();
        services.AddScoped<IRefreshTokenStore, RefreshTokenStore>();
        services.AddScoped<Halisaha.Application.Abstractions.Phones.IPhoneDevices, PhoneDeviceStore>();

        return services;
    }
}
