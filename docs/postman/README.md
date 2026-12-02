# Postman collection

`halisaha.postman_collection.json` API'nin uçtan uca akışını ve auth sözleşmesinin hata durumlarını sırayla dener:

| # | İstek | Beklenen |
|---|---|---|
| 1 | Register | 201 `{ userId, accessToken, expiresIn }` (her çalıştırmada yeni e-posta; otomatik giriş) |
| 2 | Register, aynı e-posta | 409 `auth.email_taken` |
| 3 | Login | 200 `{ userId, accessToken, expiresIn }`; token `accessToken` değişkenine yazılır |
| 4 | Login, yanlış parola | 401 `auth.invalid_credentials`, `WWW-Authenticate: Bearer` |
| 5 | Me | 200, kendi bilgilerin ve profilin |
| 6 | Me, token yok | 401 `auth.unauthenticated`, `WWW-Authenticate: Bearer` |
| 7 | Me, geçersiz token | 401 `auth.unauthenticated`, `WWW-Authenticate: Bearer error="invalid_token"` |
| 8 | Admin login | 200; token `adminToken` değişkenine yazılır |
| 9 | Me, admin | 200, `isAdmin: true`, `profile: null` (admin oyuncu değil) |
| 10 | Saha ekle (admin) | 201 `{ id }` + `Location`; Id `venueId` değişkenine yazılır |
| 11 | Saha ekle (oyuncu) | 403 `auth.forbidden` |
| 12 | Sahalar, ilçeye göre (oyuncu) | 200, yeni saha listede |
| 13 | Saha pasife al (admin) | 204 |
| 14 | Saha detayı (oyuncu) | 200, `isActive: false` (pasif saha detayda görünür, listede görünmez) |
| 15 | Olmayan saha | 404 `venue.not_found` |

Otomatik testlerin yerine geçmez (onlar `tests/` altında); demo, sunum ve elle deneme içindir.

## Kullanım

1. API'yi çalıştır: `dotnet run --project src/Halisaha.Api --launch-profile http` (adres `http://localhost:5243`).
   Saha istekleri (8–15) için bir admin gerekir. Yoksa bir kez oluştur:
   `dotnet user-secrets set "Admin:Email" "admin@halisaha.local" --project src/Halisaha.Api`,
   `dotnet user-secrets set "Admin:Password" "<parola>" --project src/Halisaha.Api`,
   `dotnet run --project src/Halisaha.Api -- create-admin`. Aynı e-posta ve parolayı environment'taki
   `adminEmail` / `adminPassword` değerlerine yaz (repodaki dosyada bilerek boş: parola repoya girmez).
2. Postman → Import → bu klasördeki iki dosyayı seç.
3. Sağ üstten **Halısaha local** environment'ını seç.
4. Collection'a sağ tıkla → **Run collection**. Sıra önemli: 3. istek token'ı yazar, 5. istek onu kullanır.

Komut satırından (Newman):

```
npx newman run docs/postman/halisaha.postman_collection.json -e docs/postman/halisaha-local.postman_environment.json --env-var adminEmail=admin@halisaha.local --env-var adminPassword=<parola>
```

## Veri

- Her çalıştırma `newman+<guid>@test.local` biçiminde yeni bir kullanıcı oluşturur; aynı veritabanında tekrar
  tekrar çalıştırılabilir, çakışma (409) olmaz. 2. istekteki 409 bilerek üretilir.
- İlçe: `districtId` = 15009 (Burdur / Merkez), seed verisinden. Environment'tan değiştirilebilir.
- Development veritabanında çalıştırırsan test kullanıcıları orada birikir; zararsızdır. Temizlemek istersen
  yalnızca bu collection'ın oluşturduğu kullanıcıları siler (profilleri cascade ile gider):

```sql
DELETE FROM "AspNetUsers" WHERE "Email" LIKE 'newman+%@test.local';
```

- 4. istek her çalıştırmada yeni kullanıcı için tek bir yanlış deneme yapar; hesap kilidine (5 deneme) ulaşmaz.
- Her çalıştırma "Newman Halısaha" adlı bir saha ekler ve pasife alır (saha silinmez, Karar 5). Development
  veritabanında birikir; listede görünmez çünkü pasif.
- Register ve login IP başına dakikada 20 istekle sınırlı (ortak kota). Bir çalıştırma 5 istek harcar (admin login dahil):
  bir dakika içinde 4'ten fazla çalıştırırsan 429 `system.rate_limited` alırsın; `Retry-After` kadar bekle.
