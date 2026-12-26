using System.Text.Json.Serialization;
using Halisaha.Api.Administration;
using Halisaha.Api.Authentication;
using Halisaha.Api.Errors;
using Halisaha.Api.Hosting;
using Halisaha.Api.Live;
using Halisaha.Api.OpenApi;
using Halisaha.Api.RateLimiting;
using Halisaha.Application;
using Halisaha.Infrastructure;
using Halisaha.Infrastructure.Authentication;
using Halisaha.Infrastructure.Authentication.RefreshTokens;
using Halisaha.Infrastructure.Email;
using Halisaha.Infrastructure.Listings;
using Halisaha.Infrastructure.Push;
using Halisaha.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// DI grafiği her ortamda uygulama açılırken doğrulanır (varsayılan yalnızca Development'ta): eksik bir kayıt
// ilk istekte 500 olarak değil, başlangıçta hata olarak görünür. Connection string kontrolüyle aynı ilke.
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateOnBuild = true;
    options.ValidateScopes = true;
});

// Yerel geliştirme: appsettings.Development.json. Production: ConnectionStrings__Halisaha ortam değişkeni.
var connectionString = builder.Configuration.GetConnectionString("Halisaha");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Connection string 'Halisaha' is not configured. " +
        "Set ConnectionStrings:Halisaha (Development: appsettings.Development.json, other environments: the ConnectionStrings__Halisaha environment variable).");
}

// Composition root: Api, Application ve Infrastructure'ı yalnızca burada birbirine bağlar.
// Controller'lar Application tiplerini kullanır; Infrastructure tipleri burada (AddInfrastructure) kalır.
builder.Services.AddApplication();
// JWT ayarları (Karar 11, L6): issuer/audience/süre appsettings.json'da; anahtar repoda değil (Development:
// user-secrets, diğer ortamlar: Jwt__SigningKey). Kurallar Infrastructure'da, uygulama açılırken doğrulanır.
// Oturum süresi (Dilim 11): appsettings.json'da, gizli değil.
builder.Services.AddInfrastructure(
    connectionString,
    jwt => builder.Configuration.GetSection(JwtOptions.SectionName).Bind(jwt),
    refreshTokens => builder.Configuration.GetSection(RefreshTokenOptions.SectionName).Bind(refreshTokens));

// İlan çözümleme (Dilim 19): model ve anahtar Ai bölümünden; anahtar repoda değil (user-secrets / Ai__ApiKey). Anahtar
// yoksa özellik kapalı (503), uygulama yine açılır.
// Ai:Provider=Fake (kurallı taklit, gerçek model değil) yalnızca Development'ta açılır: e2e ve anahtarsız deneme için.
builder.Services.AddListingParsing(
    ai => builder.Configuration.GetSection(ListingParsingOptions.SectionName).Bind(ai),
    allowFake: builder.Environment.IsDevelopment());

// E-posta (Dilim 23a): SMTP ayarları Email bölümünden; kullanıcı adı ve parola repoda değil (Email__Smtp__Username/Password).
// Development'ta Mailpit'e şifresiz gider (docker compose up -d mailpit, gelen kutusu http://localhost:8025). Eksik ayarla açılmaz.
// Başka ortamda SMTP şifreli, maildeki bağlantılar https olmak zorunda.
builder.Services.AddEmail(
    email => builder.Configuration.GetSection(EmailOptions.SectionName).Bind(email),
    allowInsecure: builder.Environment.IsDevelopment());

// Telefon bildirimi: ayar boşsa kapalı. Sinyal Google'dan geçer ama içerik taşımaz (IPhoneSignals).
builder.Services.AddPhoneAlerts(push => builder.Configuration.GetSection(PushOptions.SectionName).Bind(push));

// Canlı ortamın iki şartı (Dilim 28): gerçek istemci adresini proxy'den almak ve bağlantıları imzalayan anahtarları yeni
// sürümde kaybetmemek. İkisi de Production'da zorunlu; eksikse uygulama açılmaz.
builder.Services.AddReverseProxy(required: builder.Environment.IsProduction());
builder.Services.AddPersistentDataProtectionKeys(builder.Configuration, required: builder.Environment.IsProduction());

// Uygulamanın saati (Karar 7): handler'lar "şimdi"yi buradan alır; testler sahte saat verebilir.
// Dilim 31: seed-demo geçmiş maçları kurarken saati oynatır; yalnızca o komutta ve yalnızca Development'ta.
builder.Services.AddSingleton<TimeProvider>(
    args is [SeedDemoCommandLine.Verb] && builder.Environment.IsDevelopment() ? new DemoClock() : TimeProvider.System);

// Bildirimlerin saklama süresi (Dilim 21): 30 günden eskiler açılışta ve 6 saatte bir silinir. Komut satırı modları
// (create-admin, migrate, seed-demo, eval-listings) host'u başlatmadığı için onlarda çalışmaz.
if (builder.Configuration.GetValue(Halisaha.Api.Notifications.NotificationCleanupService.EnabledSetting, defaultValue: true))
{
    builder.Services.AddHostedService<Halisaha.Api.Notifications.NotificationCleanupService>();
}

// Dilim 22: 48 saati dolan maçların MVP sonucu 10 dakikada bir açıklanır (herkes oy verdiyse oy anında açıklanmıştır).
if (builder.Configuration.GetValue(Halisaha.Api.Notifications.MvpRevealService.EnabledSetting, defaultValue: true))
{
    builder.Services.AddHostedService<Halisaha.Api.Notifications.MvpRevealService>();
}

// Dilim 35: haftalık maçların yenisi ve hatırlatmalar, 10 dakikada bir.
if (builder.Configuration.GetValue(Halisaha.Api.Notifications.MatchScheduleService.EnabledSetting, defaultValue: true))
{
    builder.Services.AddHostedService<Halisaha.Api.Notifications.MatchScheduleService>();
}

// Kimlik doğrulama: JWT bearer (Karar 11). Doğrulama parametreleri token'ı üreten tarafla aynı JwtOptions'tan,
// aynı yerden (JwtTokenValidation) kurulur; iki taraf ayrı ayar okuyamaz. MapInboundClaims kapalı: claim'ler
// token'daki adıyla gelir ("sub" ClaimTypes.NameIdentifier'a dönüşmez; 6 Kasım'da ölçüldü, varsayılan açıktı).
// Olaylar: sub kontrolü, 401/403 gövdeleri (code + traceId) ve RFC 6750 başlığı (JwtBearerProblemEvents).
// Google'la giriş (Dilim 37): Google:ClientId ve Google:ClientSecret doluysa açılır; boşken düğme görünmez, uygulama eskisi gibi çalışır.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer().AddGoogleSignIn(builder.Configuration);
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
    {
        bearer.MapInboundClaims = false;
        bearer.TokenValidationParameters = JwtTokenValidation.CreateParameters(jwt.Value);
        bearer.Events = JwtBearerProblemEvents.Create();
    });

// Fallback policy: kendi yetki kuralı olmayan her endpoint kimliği doğrulanmış kullanıcı ister. [Authorize]
// unutulursa endpoint herkese açık kalmaz, 401 döner. Anonim endpoint'ler (register, login) [AllowAnonymous] ile
// açıkça işaretlenir. Ölçüldü: eşleşmeyen adres de bu kurala girer; anonim istek 401, giriş yapmış istek 404
// alır. Anonim istemci hangi adreslerin var olduğunu öğrenemez (AuthPipelineTests).
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Kayıt ve girişin IP başına limiti (Dilim 5): kurallar ve bilinen sınırları AuthRateLimiting'de.
builder.Services.AddAuthRateLimiting();
// Oyuncu kodu araması (Dilim 10): IP başına ayrı kota; kod tahmin etmeye karşı.
builder.Services.AddPlayerCodeRateLimiting();
// Arkadaş davet bağlantısı (Dilim 26): önizleme girişsiz; IP başına ayrı kota.
builder.Services.AddFriendLinkRateLimiting();
builder.Services.AddPublicMatchRateLimiting();
builder.Services.AddPhoneAlertRateLimiting();
// Müsaitlik ve havuz uçları (Dilim 27).
builder.Services.AddAvailabilityRateLimiting();
// Oturum yenileme ve çıkış (Dilim 11): IP başına ayrı kota.
builder.Services.AddRefreshRateLimiting();
// İlan çözümleme (Dilim 19): IP başına ayrı kota; uygulama çapındaki günlük tavan Ai:DailyLimit.
builder.Services.AddListingParseRateLimiting();
// Şifremi unuttum (Dilim 23a): IP başına ayrı kota; adres başına sınır ayrıca uygulamada.
builder.Services.AddPasswordResetRateLimiting();

// Sağlık kontrolü (Dilim 28): dışarıdan izleyen ve deploy betiği buna bakar. 5 sn'de cevap vermeyen veritabanı sağlıksızdır;
// Npgsql'in 15 saniyelik bağlantı süresi beklenmez.
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", timeout: TimeSpan.FromSeconds(5));

// Canlı bağlantı (Dilim 33): "bu sohbette bir şey değişti" sinyali.
builder.AddLiveConnection();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

builder.Services.AddControllers()
    .AddJsonOptions(options =>
        // Enum'lar JSON'da metin ("Goalkeeper"). Sayı kabul edilmez: sözleşmede tek gösterim olsun.
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)))
    .ConfigureApiBehaviorOptions(options =>
        // Model binding hataları (bozuk JSON, tanımsız enum metni) da aynı 400 biçiminde dönsün.
        options.InvalidModelStateResponseFactory = ModelBindingProblems.Create);

// OpenAPI dokümanı da enum'ları adıyla ("Forward") göstersin: doküman üreticisi controller ayarını (AddJsonOptions) okumuyor.
// Bu satır olmasaydı Scalar'da "preferredPosition": 1 gibi bir örnek görünür ve onu gönderen 400 hatası alırdı.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));

// OpenAPI dokümanı (/openapi/v1.json) + Bearer şeması: Scalar token yapıştırma alanını buradan bilir.
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BearerSecurityTransformer>();
    options.AddOperationTransformer<BearerSecurityTransformer>();
});

var app = builder.Build();

// Tek seferlik ilk admin komutu (Dilim 6, karar B): HTTP sunucusu açılmadan aynı DI ile çalışır ve çıkış koduyla
// biter. Uygulama açılışında otomatik seed değil: migrate edilmemiş DB'de açılışı patlatmaz, testleri DB'ye
// bağlamaz, admin parolası canlıda kalıcı ortam değişkeninde yaşamaz.
if (args is [CreateAdminCommandLine.Verb])
{
    return await CreateAdminCommandLine.RunAsync(app.Services, app.Configuration, app.Logger);
}

// Deploy adımı (Dilim 28): şema ve il/ilçe verisi. Yalnızca bağlantı ister; e-posta, JWT ve proxy ayarları sunucu açılırken denetlenir.
if (args is [MigrateCommandLine.Verb])
{
    return await MigrateCommandLine.RunAsync(app.Services, app.Logger);
}

// Takım dengelemeyi gösteren hazır maç (Dilim 28): yalnızca Development'ta, başka ortamda veritabanına gitmeden 2 döner.
if (args is [SeedDemoCommandLine.Verb])
{
    return await SeedDemoCommandLine.RunAsync(app.Services, app.Environment, Console.Out);
}

// Altın set ölçümü (Dilim 19): gerçek modelle, uçla aynı yoldan; HTTP sunucusu ve veritabanı açılmaz. İstekler arasında
// 10 sn: sağlayıcının dakikalık istek ve token sınırlarının ikisine de sığar (EvalListingsCommandLine.Pause).
if (args is [EvalListingsCommandLine.Verb, var goldenSetPath])
{
    return await EvalListingsCommandLine.RunAsync(app.Services, goldenSetPath, Console.Out, EvalListingsCommandLine.Pause);
}

// Her şeyden önce: istemcinin adresi ve şeması. Hız sınırı ve https yönlendirmesi bunlara bakar.
app.UseReverseProxy();

// Sonraki middleware'lerde ve controller'larda fırlayan her exception ApiExceptionHandler'a gelir.
app.UseExceptionHandler();

// API haritası yalnızca Development'ta: production'da hangi endpoint'lerin olduğu dışarı açılmaz. Fallback policy
// her endpoint'e giriş şartı koyduğu için ikisi de açıkça anonim işaretlenir (yoksa sayfa 401 verirdi).
// Scalar arayüzü: /scalar. Bearer varsayılan seçili: token'ı Authentication alanına yapıştırmak yeter.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference(options => options.AddPreferredSecuritySchemes(BearerSecurityTransformer.SchemeName))
        .AllowAnonymous();
}

app.UseHttpsRedirection();

// Routing'den sonra (WebApplication UseRouting'i en başa kendisi ekler; isimli politika endpoint'i bilmeli) ve
// kimlik doğrulamadan önce: limiti aşan istek token doğrulamasına ve controller'a hiç ulaşmaz.
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapLiveConnection();

// Anonim: izleme servisi giriş yapamaz. Cevap tek kelime (Healthy / Unhealthy, 200 / 503); nedeni yalnızca log'da.
app.MapHealthChecks("/health").AllowAnonymous();
app.MapAndroidAppLinks();

// Uygulama (Blazor WebAssembly, Dilim 12) aynı adresten: CORS gerekmez, SameSite=Strict refresh çerezi kendiliğinden
// gider. Statik dosyalar herkese açık (giriş ekranı da bir dosya). Bilinmeyen sayfa adresi (/matches/…) uygulamanın
// index.html'ine düşer, istemci yönlendirir; /api ile başlayan bilinmeyen adres düşmez, eskisi gibi JSON 401/404 alır.
app.MapStaticAssets().AllowAnonymous();
app.MapAppPages();
// /api altında eşleşmeyen adres uygulamanın sayfasına düşmesin: daha özel kalıp olduğu için bu kazanır. Giriş ister
// (fallback policy): anonim 401, giriş yapmış 404; Dilim 3'te ölçülen davranışla aynı.
app.MapFallback("api/{**rest}", () => Results.NotFound());

app.Run();
return 0;
