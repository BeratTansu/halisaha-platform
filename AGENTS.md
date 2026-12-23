# AGENTS.md

Bu repoda çalışan yapay zekâ araçları (Claude, Codex, …) ve yeni gelenler için kısa kurallar. Ürün: halısahada eksik oyuncu
bulma, takım dengeleme ve ilan çözümleme. .NET 10, ASP.NET Core Web API, EF Core, PostgreSQL 17, Blazor WebAssembly.

## Komutlar

| İş | Komut |
|---|---|
| Veritabanı ve sahte posta kutusu | `docker compose up -d` (5434, http://localhost:8025) |
| Şema ve il/ilçe verisi | `dotnet ef database update -p src/Halisaha.Infrastructure -s src/Halisaha.Api` |
| Çalıştır | `dotnet run --project src/Halisaha.Api --launch-profile https` (https://localhost:7219) |
| Derle | `dotnet build Halisaha.slnx -warnaserror` |
| Test | `dotnet test Halisaha.slnx` (Docker açık olmalı: Testcontainers) |
| Dengeleme demosu | `dotnet run --project src/Halisaha.Api -- seed-demo` (yalnızca Development) |

## Mimari

- `Api → Application ← Infrastructure`, hepsi `→ Domain`. Domain hiçbir projeye, EF'e ya da HTTP'ye bağımlı değildir.
- **İş kuralı API tarafındadır**: durum geçişi ve koşullar `Domain`'de, akış `Application` handler'ında. Controller yalnızca çevirir.
- `Halisaha.Web` ayrı bir istemcidir; diğer projelere referans vermez, iş kuralı taşımaz. Mobil de aynı API'yi kullanacak.
- Handler'lar somut sınıftır; MediatR ve AutoMapper yok. Yeni soyutlama ancak ikinci gerçek kullanımda.
- Yazma `IUnitOfWork.ExecuteInTransactionAsync` içinde. Maçı değiştiren komut önce maç satırını kilitler (`LockedMatch`).
  Profil ve maç birlikte kilitlenecekse sıra **profil → maç**. Ters sıra deadlock demektir.
- Şimdiki zaman `TimeProvider`'dan; saklanan zaman UTC. Hesaplanabilen değer saklanmaz.
- Hata cevabı ProblemDetails + `code` + `traceId`. Kontrol sırası 400 → 403 → 409.
- Okuma sorguları SQL'de DTO'ya projekte edilir; gizlilik filtresi (ad kısaltma, puan eşiği, telefon) de SQL'dedir.

## Güvenlik

- Repo herkese açık. Parola, anahtar, IP ya da gerçek kişi verisi yazılmaz; testte ve belgede de. Örnek ayar `.env.example`'a boş girer.
- Yeni uç varsayılan olarak giriş ister. `[AllowAnonymous]` bilinçli karardır; yetkisiz herkes için olumsuz test yazılır.
- E-posta, telefon, konum, parola, token ve ilan metni log'a yazılmaz.
- Geliştirme ayarları (`docker-compose.yml`, `appsettings.Development.json`, `seed-demo`) canlıda kullanılmaz.

## Değişiklik yaparken

- Her commit tek başına derlenir, uyarısız ve yeşildir. Mesaj İngilizce, conventional (`fix(app): …`), nedeni anlatır.
- Her kural değişikliği testiyle gelir. Test, kural bozulunca kırmızı olmalı: kodu bilerek boz, gör, geri al.
- Migration `src/Halisaha.Infrastructure/Persistence/Migrations`'a, kendi commit'iyle. Yayınlanmış migration değiştirilmez.
- Uç değişince `docs/postman` koleksiyonu ve README tablosu da değişir.
- Yorumlar Türkçe ve kısa: ne yaptığını değil, neden öyle olduğunu söyler.
- Push, merge ve PR'ı insan yapar.
