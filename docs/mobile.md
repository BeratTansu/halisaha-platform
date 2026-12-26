# Android uygulaması

`src/Halisaha.Mobile`, sitenin ekranlarını (`src/Halisaha.Ui`) telefonda açan bir .NET MAUI Blazor Hybrid uygulaması. İş kuralı yok;
site gibi aynı API'yi kullanır.

| | Site | Uygulama |
|---|---|---|
| Ekranlar | `Halisaha.Ui` | `Halisaha.Ui` |
| Oturum anahtarı | HttpOnly çerez, `/api/auth` | Android'in şifreli deposu, `/api/mobile/auth` |
| Bildirim | Zil sekmesi | Zil sekmesi ve telefonun kendisi |
| Paylaşma, konum | Tarayıcı | Telefonun kendisi |
| Google ile giriş | Var | Yok: Google, uygulama içindeki sayfada girişe izin vermiyor |

## Telefona kurmak

Uygulama canlı siteye bağlanır: önce `/api/mobile/auth`'u içeren sürüm sunucuya kurulmuş olmalı, yoksa giriş 401 verir.

1. GitHub → Actions → **Android** → son koşu → Artifacts → `topcu-lazim-…`. İnen zip'in içindeki `.apk`'yı telefona at.
2. Dosyaya dokun; Android "bilinmeyen kaynak" izni ister, ver.

## Kalıcı imza anahtarı

Anahtar yokken her APK başka bir geçici anahtarla imzalanır: yenisini kurmak için eskisini silmek gerekir. Bir kez üretilir ve **yedeklenir**:
kaybolursa kurulu uygulamalar bir daha güncellenemez.

```powershell
keytool -genkeypair -v -keystore topculazim.keystore -alias topculazim -keyalg RSA -keysize 4096 -validity 10000
[Convert]::ToBase64String([IO.File]::ReadAllBytes("$PWD\topculazim.keystore")) | Set-Clipboard
keytool -list -v -keystore topculazim.keystore -alias topculazim   # SHA256 satırı
```

GitHub → Settings → Secrets and variables → Actions: panodaki değer `ANDROID_KEYSTORE_BASE64`, parola `ANDROID_KEYSTORE_PASSWORD`.
Repo herkese açık; anahtar dosyası repo klasörünün dışında durur.

## Bağlantıların uygulamada açılması

Android, `https://topculazim.com.tr/.well-known/assetlinks.json` uygulamanın imzasını doğrularsa maç, takım, arkadaş ve teklif bağlantılarını
uygulamada açar. Sunucudaki `.env`'e yukarıdaki SHA256 değeri `ANDROID_CERT_SHA256` olarak yazılır ve sürüm yeniden kurulur. Play Store'dan
dağıtılınca Google kendi anahtarıyla imzalar: onun parmak izi virgülle eklenir.

## Telefon bildirimi

Yol: sunucu Firebase'e "bu telefona haber ver" der, sinyalin içi boştur; uyanan uygulama ne olduğunu bizim sunucudan okur ve gösterir. Google
ad, mesaj ya da maç görmez. Kişi Profil'den ya da teklif kartından açar; türleri Android'in kendi ayarından tek tek kapatır.

Ayar iki parçadır ve ikisi aynı Firebase projesinden gelir. Yoksa özellik görünmez, gerisi çalışır.

1. [console.firebase.google.com](https://console.firebase.google.com) → yeni proje. Google Analytics **kapalı**: açılırsa aydınlatma metni yanlış kalır.
2. Projeye Android uygulaması eklenir, paket adı `tr.com.topculazim.app`. İnen `google-services.json`'ın içeriği GitHub sırrı
   `GOOGLE_SERVICES_JSON` olur; CI pakete o koyar. Bilgisayarda denemek için dosya `src/Halisaha.Mobile/`'a konur (git görmez).
3. Proje ayarları → Hizmet hesapları → yeni özel anahtar. İnen dosya **gizlidir**: onu bilen herkes uygulamanın telefonlarına sinyal
   gönderebilir. Base64 hâli sunucudaki `.env`'e `FIREBASE_SERVICE_ACCOUNT_BASE64` olarak yazılır, dosyanın kendisi parola kasasına girer.

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("$HOME\Downloads\<inen dosya>.json")) | Set-Clipboard
```

Önce sunucu, sonra APK: eski sunucuda uygulama özelliği hiç göstermez.

Gelmiyorsa: Profil'deki durum, telefonun ayarlarında uygulamanın bildirimleri ve pil kısıtlaması; sonra sunucu kaydında `phone signals`.
Uygulama telefon ayarlarından "zorla durdur"ulduysa Android, yeniden açılana kadar hiçbir sinyali vermez.

## Bilgisayarda derlemek

Visual Studio'da ".NET Multi-platform App UI development" iş yükü kurulu olmalı. `src/Halisaha.Mobile.slnx` açılır; `Halisaha.slnx`'te bilerek
yok, API üzerinde çalışırken Android araçları gerekmesin. Başka sunucuya bağlamak için `-p:SiteAddress=https://…/`.

## Yayın derlemesi kırpılır

Release'de derleyici, .NET'in kullanılmıyor görünen parçalarını atar; Debug'da çalışan uygulama bu yüzden Release'de hata verebilir. Çerçevenin
bir bileşeni `typeof(…)` ile değil, bir `.razor` dosyasında etiket olarak kullanılır (`MobileHead.razor`).
