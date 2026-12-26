# AGENTS.md

Bu repoda çalışan yapay zekâ araçları (Claude, Codex, …) ve yeni gelenler için kısa kurallar. Ürün: Topçu Lazım; halısahada eksik
oyuncu bulma, takım dengeleme ve ilan çözümleme. .NET 10, ASP.NET Core Web API, EF Core, PostgreSQL 17, Blazor WebAssembly.

## Komutlar

| İş | Komut |
|---|---|
| Veritabanı ve sahte posta kutusu | `docker compose up -d` (5434, http://localhost:8025) |
| Şema ve il/ilçe verisi | `dotnet ef database update -p src/Halisaha.Infrastructure -s src/Halisaha.Api` |
| Çalıştır | `dotnet run --project src/Halisaha.Api --launch-profile https` (https://localhost:7219) |
| Derle | `dotnet build Halisaha.slnx -warnaserror` |
| Test | `dotnet test Halisaha.slnx` (Docker açık olmalı: Testcontainers) |
| Android uygulaması | `dotnet build src/Halisaha.Mobile` (`maui-android` iş yükü ve Android SDK) |
| Demo verisi (oynanmış ve yaklaşan maçlar, dengeleme) | `dotnet run --project src/Halisaha.Api -- seed-demo` (yalnızca Development) |
| Canlı imajı ve betikleri dene | `docker build -t ghcr.io/berattansu/halisaha-platform:local .`, sonra `deploy/test/smoke.sh local` ve `deploy/test/ops.sh local` (Linux; CI da koşar) |

## Mimari

- `Api → Application ← Infrastructure`, hepsi `→ Domain`. Domain hiçbir projeye, EF'e ya da HTTP'ye bağımlı değildir.
- **İş kuralı API tarafındadır**: durum geçişi ve koşullar `Domain`'de, akış `Application` handler'ında. Controller yalnızca çevirir.
- Ekranlar `Halisaha.Ui`'da; onu tarayıcıda `Halisaha.Web`, Android'de `Halisaha.Mobile` açar. Üçü de API projelerine referans vermez, iş
  kuralı taşımaz. Cihaza göre değişen her şey (`IRefreshTokenVault`, `ILinkSharer`, `IDeviceLocation`, `IPhoneAlertPlatform`, `SiteAddress`) `Device/` ve `Session/`'daki
  arayüzden geçer; paylaşılan adres `NavigationManager`'dan alınmaz, telefonda o uygulamanın iç adresidir.
- Misafir (girişsiz) hangi sayfada ne görür: yalnızca `Layout/GuestPages.cs`; orada adı geçmeyen sayfa kapalıdır. Verisi `/api/public/…`'ten
  gelir, cevabı ayrı tiptir ve kişi bilgisi, takım adı, açıklama taşımaz.
- `Halisaha.Mobile` `Halisaha.slnx`'te değildir (Android araçları ister): kendi CI işi var, anlatımı `docs/mobile.md`.
- Kullanıcının gördüğü ad `Brand` (Web) ve `ProductName` (mailler) sabitlerinden gelir; metne elle yazılmaz.
- Handler'lar somut sınıftır; MediatR ve AutoMapper yok. Yeni soyutlama ancak ikinci gerçek kullanımda.
- Yazma `IUnitOfWork.ExecuteInTransactionAsync` içinde. Maçı değiştiren komut önce maç satırını kilitler (`LockedMatch`).
  Birlikte kilitlenecekse sıra **profil → takım → maç**. Ters sıra deadlock demektir. Kilit izlenen varlık yokken alınır.
  Rakibi platformda olan maçın kilidi karşı maçı da kilitler ve yükler (`Match.Opponent`): iki kadroya bakan kural ancak öyle doğrudur.
- İki takımın ortak kararı (saha, saat değişikliği, skor) `MatchPairing`'de; tek taraflı yazan yeni bir yol açılmaz.
- Kalıcı takım kodda `Squad`: `Team` bir maçın A/B yarısının adı. Ekranda ve belgede "takım".
- Şimdiki zaman `TimeProvider`'dan; saklanan zaman UTC. Hesaplanabilen değer saklanmaz.
- Canlı bağlantı (`/api/live`, SignalR) yalnızca "şu sohbet değişti" der; metin ve ad taşımaz, istemci her zamanki uçtan okur. Alıcılar
  her sinyalde veritabanından. Bağlantılar tek sürecin belleğinde: ikinci API sunucusu ortak kanal ister.
- Telefon bildirimi de öyle: Google'dan (Firebase) geçen sinyal boştur, içeriğe alan eklenmez. Telefon ne olduğunu `/api/mobile/phone/alerts`'ten
  kendi anahtarıyla okur, cümleyi istemci kurar. Zile eklenen her bildirim türü telefona da gider; kanalı `PhoneAlertText`'te.
- Hata cevabı ProblemDetails + `code` + `traceId`. Kontrol sırası 400 → 403 → 409.
- Okuma sorguları SQL'de DTO'ya projekte edilir; gizlilik filtresi (ad kısaltma, puan eşiği, telefon) de SQL'dedir.

## Güvenlik

- Repo herkese açık. Parola, anahtar, IP ya da gerçek kişi verisi yazılmaz; testte ve belgede de. Örnek ayar `.env.example`'a boş girer.
- Aynı e-posta tek başına hesabı açmaz: kayıtta e-posta doğrulanmıyor. Google yalnızca adresi kanıtlanmış hesaba kendiliğinden bağlanır
  (`GoogleSignInHandler`), gerisinde parola sorulur.
- Yeni uç varsayılan olarak giriş ister. `[AllowAnonymous]` bilinçli karardır; yetkisiz herkes için olumsuz test yazılır.
- E-posta, telefon, konum, parola, token, mesaj ve ilan metni log'a yazılmaz. Canlı bağlantının token'ı adrestedir: istek adresini
  yazan bir log açılmaz.
- Geliştirme ayarları (`docker-compose.yml`, `appsettings.Development.json`, `seed-demo`) canlıda kullanılmaz. Canlının dosyaları `deploy/`,
  anlatımı `docs/deploy.md`.
- Migration bir önceki sürümü bozmaz: `deploy.sh` şemayı eski sürüm çalışırken günceller. Kolon silmek iki sürümde yapılır.
- Uygulamanın veritabanı rolü tablo açamaz ve değiştiremez; çalışma anında DDL yazılmaz.

## Değişiklik yaparken

- Her commit tek başına derlenir, uyarısız ve yeşildir. Mesaj İngilizce, conventional (`fix(app): …`), nedeni anlatır.
- Her kural değişikliği testiyle gelir. Test, kural bozulunca kırmızı olmalı: kodu bilerek boz, gör, geri al.
- Migration `src/Halisaha.Infrastructure/Persistence/Migrations`'a, kendi commit'iyle. Yayınlanmış migration değiştirilmez.
- Uç değişince `docs/postman` koleksiyonu ve README tablosu da değişir.
- Yorumlar Türkçe ve kısa: ne yaptığını değil, neden öyle olduğunu söyler.
- Push, merge ve PR'ı insan yapar.
