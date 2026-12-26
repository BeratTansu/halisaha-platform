# Topçu Lazım

*Bir adam mı lazım? Bu akşam tamamla.*

Halısaha maçında eksik oyuncuyu bulan web uygulaması: Ahmet maçı açar ve "2 kişi eksik" der, Mert yakınındaki maçı görüp başvurur ya da
müsait olduğunu söyler ve davet alır. Kadro tamamlanınca takımlar dengelenir, maçtan sonra oyuncular birbirini puanlar.

Burdur Mehmet Akif Ersoy Üniversitesi, Yazılım Mühendisliği bitirme projesi. Geliştirme sürüyor; henüz yayında değil.

## Neler var

- Giriş yapmadan maç arama ve maça bakma; hesap ancak katılmak ya da maç açmak isteyince istenir (kişi adı misafire gelmez)
- Maç açma ve düzenleme (saha, saat, ücret; kadro haber alır), başvuru, davet, kadro, +1 misafir
- E-posta ya da Google ile kısa kayıt; pozisyon ilk başvuruda sorulur. Paylaşılan maç girişsiz açılır (saat, saha, eksik sayısı; kişi
  bilgisi yok)
- Konuma, ilçeye, güne ve oyuncuya uygun maç araması (gün başına maç sayısı, az maç varsa yakın ilçeler); müsaitlik havuzu
- **Haftalık maç:** "Her hafta" denince haftaya yenisi kendiliğinden açılır, eski kadroya "Bu hafta var mısın?" sorulur; cevap bekleyenlerin
  yeri maça iki gün kalana dek tutulur. Maçtan bir gün önce kadroya hatırlatma
- Kişi başı ücret bilgisi (isteğe bağlı; ödeme uygulamadan geçmez)
- **Takım dengeleme:** genetik algoritma; güç, pozisyon uyumu, hat eşleşmesi, özellik dengesi ve çeşitliliği birlikte iyileştirir.
  Deneyler ve başka yöntemlerle karşılaştırma: [`experiments/`](experiments/README.md)
- **İlan çözümleme:** "Yarın 21:00 Kartal, 7'ye 7, 3 kişi eksik" metninden formu bir dil modeli doldurur (Groq). Anahtar yoksa özellik
  kapalıdır. Kimlik bilgileri gitmeden gizlenir. Şu anki modelin doğruluğu henüz ölçülmedi: [`docs/ai/`](docs/ai/README.md)
- Skor, gol ve asist (oyuncu yazar, organizatör onaylar), istatistikler, arkadaşlar arasında sıralama
- Kadro sohbeti ve arkadaşlar arası mesaj: anında iletim (SignalR), gönderildi / ulaştı / görüldü tikleri, mesaj silme (yalnızca metin;
  süresi dolunca silinir)
- **Telefon bildirimi** (Android, isteğe bağlı): zildeki her olay ve yeni mesaj. Google'dan geçen sinyal boştur, uygulama içeriği bizim
  sunucudan okur; ayarı [docs/mobile.md](docs/mobile.md)'de
- **Kalıcı takım:** davet bağlantısı, kaptan ve yardımcılar; takım maçında üyelere "var mısın?" sorulur, kadroyu kaptan seçer, boş yer
  istenirse ilana çıkar
- Ana sayfa (sıradaki maç, cevap bekleyenler) ve tempo: Keyfine, Dengeli, Rekabetçi
- Puanlama, maçın oyuncusu, arkadaşlar, hazır avatar (forma ve numara), bildirimler, şikâyet ve askı
- **Yönetici paneli** (`/admin`): yapılacaklar ve haftalık gidiş, sahalar ve oyuncuların saha önerileri, üyeler, maçlar (salt
  okunur), şikâyetler, askılar, işlem kaydı. Üyenin telefonu, e-postası ve sohbetleri panele hiç gelmez
- Maç sayfasında Google Haritalar'da yol tarifi, işletmenin telefonu ve özellikler (kapalı/açık, kaça kaç, duş, otopark)

## Çalıştırma

Gerekenler: .NET 10 SDK ve Docker Desktop.

```powershell
docker compose up -d                                  # PostgreSQL (5434) ve sahte posta kutusu (http://localhost:8025)
dotnet tool install --global dotnet-ef --version "10.0.*"
dotnet dev-certs https --trust
dotnet user-secrets set "Jwt:SigningKey" "<en az 32 bayt, Base64>" --project src/Halisaha.Api
dotnet ef database update -p src/Halisaha.Infrastructure -s src/Halisaha.Api
dotnet run --project src/Halisaha.Api --launch-profile https
```

Uygulama: <https://localhost:7219>, API belgesi: <https://localhost:7219/scalar>. İmza anahtarı üretmek için PowerShell'de:

```powershell
$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)
```

**Google ile giriş** isteğe bağlıdır; ayar yokken düğme görünmez. Denemek için Google Cloud'daki istemcinin yönlendirme adreslerine
`https://localhost:7219/api/auth/google/callback` eklenir, sonra:

```powershell
dotnet user-secrets set "Google:ClientId" "<istemci kimliği>" --project src/Halisaha.Api
dotnet user-secrets set "Google:ClientSecret" "<gizli anahtar>" --project src/Halisaha.Api
```

**Demo verisi:** `dotnet run --project src/Halisaha.Api -- seed-demo` on sekiz hesapla hazır bir sahne kurar: beş haftada oynanmış
maçlar (skor, gol, asist, puan, maçın oyuncusu), onay bekleyen bir maç, haftalık maçlar, eksik oyuncu arayan maçlar, arkadaşlar, mesajlar ve dengelenmemiş,
dolu bir karma maç. Giriş bilgilerini yazar; yalnızca geliştirmede çalışır. Sayılar uydurma demo verisidir.

**Testler:** `dotnet test Halisaha.slnx`. Docker açık olmalı; veritabanı testleri gerçek PostgreSQL'de koşar. API'nin uçtan uca
koleksiyonu: [`docs/postman/`](docs/postman/README.md).

## Mimari

```mermaid
flowchart LR
    B["Tarayıcı<br/>Blazor WebAssembly"] -->|HTTPS| C["Caddy"]
    C --> API
    subgraph S["ASP.NET Core Web API (.NET 10)"]
        API["Api"] --> APP["Application<br/>akış"]
        APP --> DOM["Domain<br/>kurallar"]
        INF["Infrastructure<br/>EF Core, kimlik, e-posta"] --> APP
    end
    INF --> DB[("PostgreSQL 17")]
    INF -.-> LLM["Groq"]
    INF -.->|"boş sinyal"| FCM["Firebase"]
```

- İş kuralları `Domain`'dedir; veritabanını, HTTP'yi ve ekranı bilmez. `Application` akışı yönetir, `Infrastructure` dış dünyayı bağlar.
- Ekranlar (`Halisaha.Ui`) ayrı bir istemcidir ve kural taşımaz: aynı ekranları tarayıcıda `Halisaha.Web`, Android'de `Halisaha.Mobile` açar
  ([docs/mobile.md](docs/mobile.md)).
- Aynı maça aynı anda gelen iki istek satır kilidiyle sıraya girer; son yer iki kişiye verilmez.
- Gizlilik kuralları (kısaltılmış ad, telefon, az sayıda puan) sorgunun içindedir: veri sunucudan hiç çıkmaz.

Kod kuralları: [`AGENTS.md`](AGENTS.md). Projelerin adındaki `Halisaha`, ürün adı seçilmeden önceki çalışma adıdır.

## Yayın

CI her değişiklikte derler, testleri koşar, paket açığı ve sır tarar, canlının imajını derleyip canlı ayarlarla açar. `main`'de imaj
GitHub Container Registry'ye konur. Sunucuya kurulum, yedek ve geri yükleme: [`docs/deploy.md`](docs/deploy.md).

## Nasıl geliştirildi

Ürün kararlarını ve tasarımı ben verdim; kodun büyük kısmını yapay zekâ (Claude) yazdı, her parçayı inceledim. Çalışma biçimi:

1. Her özellik önce karar olarak yazılır: seçenekler, artıları ve eksileri, kabul edilen riskler.
2. Kod küçük commit'lerle gelir; her biri tek başına derlenir ve testleri geçer.
3. Testlerin işe yaradığı ayrıca denenir: kural bilerek bozulur, testin kırmızı olduğu görülür. Yeşil kalan test düzeltilir.
4. Başka bir yapay zekâ aracı (Codex) kodu bağımsız inceler; bulguları tek tek çalıştırılarak doğrulanır.

Berat Tansu Çabuk
