# Takım dengeleme deneyleri (Dilim 25 Parti 2)

Ürün kodundan ayrı bir konsol projesi. Ürünün `Halisaha.Domain` sınıflarını (`BalanceCriteria`, `GeneticTeamBalancer`,
Dilim 18'in `TeamBalancer`'ı, `Lineups`) olduğu gibi kullanır, sonuçları CSV'ye yazar. Deney tasarımı Dilim 24 dokümanında
("Takım dengeleme: problem tanımı ve literatür", Deneyler bölümü).

## Çalıştırma

Repo kökünden, süreler anlamlı olsun diye Release ile:

```powershell
dotnet run -c Release --project experiments/Halisaha.Experiments -- all
dotnet run -c Release --project experiments/Halisaha.Experiments -- d2 d6 --out C:\temp\sonuclar
```

`--quick` aynı kodu birkaç kadroyla koşar (testler bunu kullanır). Varsayılan çıktı `experiments/results/`; `environment.txt`
ölçümün yapıldığı makineyi yazar. Süre ölçülen işler sırayla koşar; ölçümden önce JIT ısınması yapılır.

## Deneyler

| Deney | Soru | Çıktı |
|---|---|---|
| D1 | 3'e 3 – 5'e 5'te tam arama gerçek en iyiyi bulur; GA ne kadar yaklaşır? Tek koşuda turnuva 2 ile 3; ürün (dört başlangıç). | `d1-runs`, `d1-summary`, `d1-convergence` |
| D2 | 5'e 5'ten 11'e 11'e süre ve kalite. | `d2-runs`, `d2-summary` |
| D3 | GA, Dilim 18'in tam araması + yerleşim kuralından beş ölçütün her birinde ne kadar iyi? | `d3-runs`, `d3-summary` |
| D4 | Ağırlıklı GA'nın çözümü NSGA-II cephesinin neresinde; ağırlıklar değişince ne olur? | `d4-front`, `d4-summary`, `d4-weights` |
| D5 | Tek koşuda yerel arama, seçkincilik, onarım (ceza yerine), turnuva 2 ne katıyor? | `d5-runs`, `d5-summary` |
| D6 | Hat eşleşmesi yokken bölüşüm + Macar algoritması kesin çözer; ne kadar sürer, GA aynı sonucu bulur mu? | `d6-runs`, `d6-summary` |
| D7 | Süre bütçesi bolken daha büyük popülasyon, daha çok nesil ya da birkaç bağımsız başlangıç neyi değiştirir? Ürünün dört başlangıcı buradan. | `d7-runs`, `d7-summary` |

Fark sütunları **puan** cinsinden: `gap_points = 100 × (maliyet − en iyi maliyet)`, yani ekrandaki "Denge N / 100" ölçeğinde
kaç puan geride.

## Veri

Gerçek kullanıcı verisi yok (Karar 30-1). Kadrolar `SyntheticRosters` ile tohumlu üretilir: seviye ortalama 3 sapma 1,
pozisyonlar %35 / %35 / %30, özellikler güç + pozisyon profili + gürültü, oyuncuların ~%70'i arkadaş gruplarında. Dağılımlar
uzman tahminidir; sonuçlar bu varsayımlara bağlıdır.

## Ürünle ilişki

Deneyler ürünün iki iç kancasını kullanır (`GeneticOptions.Weights`, `GeneticOptions.Penalty`); ürün ikisini de kullanmaz.
NSGA-II, Macar algoritması ve kesin yöntem yalnızca bu projede.

## Sonuçlar (13 Aralık 2026, `results/`)

Bulut sanal makinesi, 2 çekirdek, .NET 10, Release (`results/environment.txt`). Ayrıntı, grafikler ve yorum Dilim 24
dokümanının "Deney sonuçları" bölümünde.

- **D1:** 5'e 5'te tek koşu gerçek en iyiyi 200 koşunun %53,5'inde buldu (turnuva 3: %45); ürün (4 başlangıç) %92,5,
  ortalama fark 0,07 puan, 43 ms. 3'e 3 ve 4'e 4'te ürün her koşuda en iyide.
- **D2:** Ürün 7'ye 7'de ortalama 75 ms, 11'e 11'de 245 ms (en yavaş 320 ms). Bilinen en iyiye ortalama fark 0,1–0,8 puan.
- **D3:** Toplam puan bugünkü yönteme göre 7'ye 7'de 79,7 → 92,0 (90 kadronun hepsinde GA önde). Güçte GA 1–2 puan geride
  (7'ye 7'de 99,7 → 98,3); 5'e 5'te pozisyon uyumunda da 2,6 puan.
- **D4:** 10 kadronun hiçbirinde NSGA-II cephesinden bir çözüm ağırlıklı GA'nın çözümüne baskın değil.
- **D5 (tek koşu):** En büyük katkı yerel aramanın (yoksa ortalama fark 1,29 → 1,92 puan); onarım cezadan iyi (ceza ve
  yerel arama yokken 4,55 puan).
- **D6:** Hat eşleşmesi yokken kesin yöntem 7'ye 7'de 16 ms, 8'e 8'de 86 ms; ürün GA aynı sonucu 7'ye 7'de %70 buldu.
  GA'nın gerekçesi hat eşleşmesi ve büyük kadrolar.
- **D7:** Daha çok nesil kazandırmıyor, bağımsız başlangıç kazandırıyor: 7'ye 7'de ortalama fark tek koşuda 1,28, dört
  başlangıçta 0,56 puan (72 ms). Ürün dört başlangıca geçti.
