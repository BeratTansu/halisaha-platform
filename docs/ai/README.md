# İlan çözümleme — altın set (Dilim 19)

`listing-golden-set.json`, ilan çözümlemenin **gerçek modelle** ölçüldüğü örnek ilanlar ve beklenen form değerleridir (karar
19-11, 19-12). Sunumdaki doğruluk sayısı buradan gelir; ölçülmeden sayı söylenmez.

## Koşturma

```powershell
# Bir kez: anahtar repoda değil, bilgisayarındaki gizli ayarlarda durur.
dotnet user-secrets set "Ai:ApiKey" "gsk_..." --project src/Halisaha.Api
# İsteğe bağlı: başka bir model denemek için (Groq konsolundaki model listesinden).
dotnet user-secrets set "Ai:Model" "llama-3.3-70b-versatile" --project src/Halisaha.Api

dotnet run --project src/Halisaha.Api -- eval-listings docs/ai/listing-golden-set.json
```

Komut HTTP sunucusunu ve veritabanını açmaz; uçla aynı yolu kullanır (maskele → modele sor → kurallar). İstekler arasında
2 sn bekler (bedava katmanın dakikalık sınırı). Çıktı: ilan başına yanlış alanlar, alan bazında doğruluk, tam doğru ilan oranı,
ortanca ve en uzun süre. Anahtar yoksa çıkış kodu 2.

## Set

- `now`: setin "bugün"ü (Perşembe 10 Aralık 2026, 13:00 İstanbul). "Yarın", "cuma" buna göre; set hangi gün koşulursa koşulsun
  aynı soruyu ölçer.
- `venues`: sahte saha listesi; eşleştirme bunlarla yapılır.
- `cases[].expected`: kurallardan geçtikten sonra formda görünmesi gereken değer; `null` = alan boş kalmalı ("SEÇ").
- İlanların ilk sürümünü Claude yazdı (gerçek WhatsApp ilanlarına benzetilerek). Gerçek ilan eklerken **isim ve telefonu sil**:
  bu dosya repoda duruyor.
