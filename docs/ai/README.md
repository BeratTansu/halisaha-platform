# İlan çözümleme — altın set (Dilim 19)

`listing-golden-set.json`, ilan çözümlemenin **gerçek modelle** ölçüldüğü örnek ilanlar ve beklenen form değerleridir (karar
19-11, 19-12). Sunumdaki doğruluk sayısı buradan gelir; ölçülmeden sayı söylenmez.

## Koşturma

```powershell
# Bir kez: anahtar repoda değil, bilgisayarındaki gizli ayarlarda durur.
dotnet user-secrets set "Ai:ApiKey" "gsk_..." --project src/Halisaha.Api
# İsteğe bağlı: başka bir model denemek için (Groq konsolundaki model listesinden).
dotnet user-secrets set "Ai:Model" "<model>" --project src/Halisaha.Api

dotnet run --project src/Halisaha.Api -- eval-listings docs/ai/listing-golden-set.json
```

Komut HTTP sunucusunu ve veritabanını açmaz; uçla aynı yolu kullanır (maskele → modele sor → kurallar). İstekler arasında
10 sn bekler (26 ilan yaklaşık 5 dakika). Çıktı: ilan başına yanlış alanlar, alan bazında doğruluk, tam doğru ilan oranı,
ortanca ve en uzun süre. Anahtar yoksa çıkış kodu 2.

## Model ve sınırlar

- Model `openai/gpt-oss-120b`. Önceki model (`llama-3.3-70b-versatile`) 16 Ağustos 2026'da Groq'ta kapandı; yerine önerilen bu.
- Groq'un yayımladığı sınırlar (22 Aralık 2026'da bakıldı): dakikada 10 istek, günde 100 istek, dakikada 8.000 ve günde 200.000
  token. Sayfa bunların hangi pakete ait olduğunu net söylemiyor; kesin sayı hesabın kendi "Limits" sayfasında.
- Bir ölçüm günlük 100 isteğin 26'sını harcar. Uygulamanın kendi tavanı 80 (`Ai:DailyLimit`), ölçüm bu sayaca girmez: yoğun bir
  günde ikisi birlikte 100'ü aşabilir.
- Model cevaptan önce düşünür ve bu da token harcar. `Ai:ReasoningEffort` `low`, `Ai:MaxOutputTokens` 1000: ikisi de tahmin. İlk
  ölçümde uygulama log'undaki `tokens in …, out …` satırına bak; `out` hep 1000'in çok altındaysa sınır indirilebilir. Akıl
  yürütmeyen bir model denersen `Ai:ReasoningEffort`'u boşalt.
- **Bu modelle doğruluk henüz ölçülmedi.** Sayı, komut gerçek anahtarla koşulunca buraya yazılır.

## Set

- `now`: setin "bugün"ü (Perşembe 10 Aralık 2026, 13:00 İstanbul). "Yarın", "cuma" buna göre; set hangi gün koşulursa koşulsun
  aynı soruyu ölçer.
- `venues`: sahte saha listesi; eşleştirme bunlarla yapılır.
- `cases[].expected`: kurallardan geçtikten sonra formda görünmesi gereken değer; `null` = alan boş kalmalı ("SEÇ").
- İlanların ilk sürümünü Claude yazdı (gerçek WhatsApp ilanlarına benzetilerek). Gerçek ilan eklerken **isim ve telefonu sil**:
  bu dosya repoda duruyor.
