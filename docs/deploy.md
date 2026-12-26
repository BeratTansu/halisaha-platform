# Canlıya kurulum ve bakım

Tek sunucu, üç konteyner: Caddy (HTTPS) → API (Blazor dosyaları dahil) → PostgreSQL 17. İmajı CI yayımlar, sunucuya kurulum elle
tek komuttur. Dosyalar `deploy/` klasöründe.

| Dosya | İşi |
|---|---|
| `compose.prod.yml` | Servisler, ağlar, volume'lar |
| `caddy/Caddyfile` | HTTPS, güvenlik başlıkları, log'da adres yazmama |
| `db/` | Roller ve yetkiler (ilk açılışta ve geri yüklemede) |
| `.env.example` | Ayar listesi; doldurulmuş hâli `.env`, yalnızca sunucuda ve parola yöneticisinde |
| `deploy.sh` | İmaj → yedek → migrate → yeni sürüm |
| `backup.sh`, `restore.sh` | Şifreli yedek, geri yükleme ve deneme |
| `dc.sh` | `docker compose`un canlı ayarlarla hâli |
| `test/` | CI'ın bunları resmi imajlarla denediği betikler; dolu bir `.env` varsa çalışmaz |

`<…>` içindekiler yer tutucudur; gerçek adres ve parola repoya yazılmaz.

`sahayagel` geçen klasör, görev, yedek ve compose proje adları ürünün eski adıdır ve **bilerek değişmez**: volume'lar compose adına
bağlıdır, değişirse sunucu boş bir veritabanıyla açılır. Kullanıcı bunları görmez.

## İlk kurulum

### 1. Hazır olması gerekenler

- Ubuntu 24.04 sunucu (2 çekirdek, 3 GB) ve adresi: `<SUNUCU_IP>`
- Alan adının A kaydı `<SUNUCU_IP>`'ye bakıyor. **AAAA (IPv6) kaydı açılmaz:** Docker ağı IPv4; IPv6 ziyaretçilerin hepsi tek adres
  görünür ve hız sınırını birlikte doldururdu.
- E-posta kutusu ve SMTP bilgileri. Uygulama bu ayarlar boşken açılmaz.
- GHCR'daki paket herkese açık (GitHub → Packages → halisaha-platform → Package settings → Change visibility). İlk yayımda özeldir;
  imajda sır yok, repo zaten açık.

Sertifika alınmadan önce A kaydının yayıldığını kendi bilgisayarından gör: `nslookup topculazim.com.tr`

### 2. Yedek anahtarı (kendi bilgisayarında)

Yedekler sunucunun açamayacağı biçimde şifrelenir: sunucuda yalnızca açık anahtar durur.

```powershell
winget install FiloSottile.age
age-keygen -o sahayagel-yedek.key
```

Ekrana gelen `age1…` açık anahtardır, `.env`'e girer. `sahayagel-yedek.key` dosyası parola yöneticisine girer. **Kaybolursa
yedeklerin hiçbiri açılamaz.**

### 3. Sunucu

Docker'ı resmi depodan kur: <https://docs.docker.com/engine/install/ubuntu/>. Sonra:

```bash
sudo apt install -y git age rclone
sudo adduser --disabled-password --gecos "" deploy
sudo usermod -aG docker deploy          # docker grubu root'a denktir; bu kullanıcıya yalnızca SSH anahtarıyla girilir
sudo ufw allow OpenSSH && sudo ufw allow 80 && sudo ufw allow 443 && sudo ufw enable
sudo install -d -o deploy -g deploy /opt/sahayagel
sudo -iu deploy git clone https://github.com/BeratTansu/halisaha-platform.git /opt/sahayagel
```

`ufw` Docker'ın yayınladığı portları engellemez. Bu yüzden compose'da yalnızca Caddy port yayınlar; veritabanına port **ekleme**.

### 4. Ayarlar

`deploy` kullanıcısıyla:

```bash
cd /opt/sahayagel/deploy
cp .env.example .env && chmod 600 .env
nano .env
```

Doldurduktan sonra bir kopyasını parola yöneticisine koy. `.env` yedekte yoktur.

`GOOGLE_CLIENT_ID` ve `GOOGLE_CLIENT_SECRET` isteğe bağlıdır: ikisi de boşken Google düğmesi görünmez, yalnızca biri doluysa uygulama
açılmaz. Google Cloud'daki yönlendirme adresi harfi harfine `https://<SITE_DOMAIN>/api/auth/google/callback` olmalı.

`FIREBASE_SERVICE_ACCOUNT_BASE64` isteğe bağlıdır: boşken telefon bildirimi kapalıdır, bozuksa uygulama açılmaz. Nasıl alınacağı
[mobile.md](mobile.md)'de. Sunucu dışarıya `oauth2.googleapis.com` ve `fcm.googleapis.com` adreslerine çıkar.

### 5. Kur ve yöneticiyi oluştur

Etiket, `main`'deki commit'in tam SHA'sı. CI koşusunun özetinde hazır komut olarak yazar.

```bash
cd /opt/sahayagel
deploy/deploy.sh <commit-sha>

read -rp "E-posta: " Admin__Email; read -rsp "Parola: " Admin__Password; export Admin__Email Admin__Password
deploy/dc.sh run --rm -e Admin__Email -e Admin__Password api create-admin
unset Admin__Email Admin__Password
```

Sahalar panelden eklenir: yönetici hesabıyla gir, **Sahalar → Saha ekle**. Açık saha yokken kimse maç açamaz.

İlk `migrate`'te `__EFMigrationsHistory` için iki `fail:` satırı görünür: tablo henüz yoktur, hata değildir. Sonucu son satır söyler
(`Database is up to date: … 81 provinces.`).

### 6. Gece yedeği

`sudo nano /etc/cron.d/sahayagel`:

```
30 3 * * * deploy /opt/sahayagel/deploy/backup.sh 2>&1 | logger -t sahayagel-yedek
```

Sunucu dışına kopya (Backblaze B2): özel (private) kova, yalnızca o kovaya yetkili bir uygulama anahtarı, `rclone config` ile `b2`
adında hedef, `.env`'de `BACKUP_REMOTE=b2:<kova>/sahayagel`. Dışarıda 30 gün kuralını betik değil kovanın yaşam döngüsü (lifecycle)
kuralı uygular. **B2 adımı henüz gerçek hesapla denenmedi.**

Sunucuda 7 gün durur. Son yedeklere bak: `ls -lh deploy/backups`, gecenin çıktısı: `journalctl -t sahayagel-yedek`. Yedek alınamazsa
haber veren bir şey **yok**; haftada bir bakılır.

### 7. Canlı saymadan önce

- [ ] `https://topculazim.com.tr/health` → `Healthy`; `http://` adresi `https://`'e gidiyor
- [ ] İki farklı ağdan (ev interneti ve telefon hattı) biri giriş sınırını doldurunca öteki etkilenmiyor
- [ ] "Parolamı unuttum" maili gerçek bir kutuya geliyor ve bağlantısı çalışıyor
- [ ] `deploy/restore.sh --check` gerçek bir yedekle geçti
- [ ] Sunucu yeniden başlatılınca (`sudo reboot`) site kendiliğinden açılıyor
- [ ] İzleme servisi `/health`'e bakıyor

## Yeni sürüm

```bash
cd /opt/sahayagel && git pull
deploy/deploy.sh <commit-sha>
```

Geçiş sırasında istekler birkaç saniye bekleyebilir. Bir adım hata verirse:

| Nerede durdu | Ne oldu |
|---|---|
| imaj, yedek | Hiçbir şey değişmedi |
| migrate | Eski sürüm çalışıyor. Hata veren migration geri alınır, ondan öncekiler uygulanmış olabilir |
| yeni sürüm | Önceki sürüme kendiliğinden dönüldü; şema yeni kaldı |

Bu tablonun son iki satırı bir kural koyar: **migration, bir önceki sürümü bozmaz.** Kolon ya da tablo silmek iki sürümde yapılır (önce
kod kullanmayı bırakır, sonraki sürüm siler).

**Geri dönmek:** `deploy/deploy.sh <eski-sha>`. Kod döner, şema dönmez.

**Ayar değişince:** `.env`'i düzenle, çalışan etiketle yeniden kur (`cat deploy/.release`). Veritabanı parolaları istisnadır: `.env`'deki
değer yalnızca ilk açılışta okunur. Önce rolde değiştir, sonra `.env`'de:
`deploy/dc.sh exec db psql -U postgres -c '\password halisaha_app'`

## Alan adı değişince

Sıra önemlidir: önce dışarısı hazır olur, en son site geçer.

1. Yeni adın A kaydı `<SUNUCU_IP>`'ye bakar (AAAA yok). `nslookup <yeni-ad>` doğru adresi göstermeden devam etme: sertifika alınamaz.
2. Google Cloud'da yeni yönlendirme adresi eskisinin **yanına** eklenir: `https://<yeni-ad>/api/auth/google/callback`.
3. `.env`'de yalnızca `SITE_DOMAIN` değişir, sonra `deploy/deploy.sh <commit-sha>`. Parola yöneticisindeki kopya da yenilenir.
4. `https://<yeni-ad>/health`, giriş, Google ile giriş ve "parolamı unuttum" denenir; izleme servisinin adresi değişir.

Eski adres o anda çalışmayı bırakır, gönderilmiş bağlantılar açılmaz ve herkes yeniden giriş yapar (çerez adrese bağlıdır). Posta
ayrı bir iştir: gönderen adres eski adla kalabilir, yeni adın MX, SPF, DKIM ve DMARC kayıtları hazır olunca `.env`'de değişir.

## Geri yükleme

Anahtar sunucuya dosya olarak konmaz, SSH üzerinden akar. Kendi bilgisayarında:

```powershell
# Ayda bir deneme: yanda açar, sayar, siler. Canlıya dokunmaz.
Get-Content sahayagel-yedek.key | ssh deploy@<SUNUCU_IP> "/opt/sahayagel/deploy/restore.sh --check /opt/sahayagel/deploy/backups/<yedek>.dump.age"

# Gerçek: canlıyı yedekle değiştirir. Yedekten sonraki her şey gider.
Get-Content sahayagel-yedek.key | ssh deploy@<SUNUCU_IP> "/opt/sahayagel/deploy/restore.sh /opt/sahayagel/deploy/backups/<yedek>.dump.age"
```

Yedek önce yan bir veritabanına açılır; bozuk, yarım ya da tutarsızsa canlıya dokunulmaz. Değiştirince eski veritabanı silinmez, adı
`before_restore_<zaman>` olur. Yanlış yedeği yüklediysen ona dönüş:

```bash
deploy/dc.sh stop api
deploy/dc.sh exec db psql -U postgres -c 'ALTER DATABASE halisaha RENAME TO yanlis_yedek'
deploy/dc.sh exec db psql -U postgres -c 'ALTER DATABASE before_restore_<zaman> RENAME TO halisaha'
deploy/dc.sh start api
```

**Sunucu tamamen gittiyse:** yeni sunucuda ilk kurulumun 3–5. adımları (`.env` parola yöneticisinden), sonra dışarıdaki son yedekle
`restore.sh`. Data Protection anahtarları yedekte bilerek yok: yalnızca bekleyen parola sıfırlama ve arkadaş davet bağlantıları geçersiz olur.

## Günlük işler

| İş | Komut (`/opt/sahayagel` içinde) |
|---|---|
| Durum | `deploy/dc.sh ps` |
| Uygulama log'u | `deploy/dc.sh logs --tail 100 -f api` |
| Hataları bulmak | `deploy/dc.sh logs --since 1h api \| grep -A5 fail:` (kullanıcının gördüğü `traceId` henüz log'a yazılmıyor; saatiyle aranır) |
| Veritabanına bakmak | `deploy/dc.sh exec db psql -U halisaha_app halisaha` |
| Disk | `df -h`, `docker system df`; kullanılmayan eski imajlar: `docker image prune -a` |

`docker compose down -v` **çalıştırma**: `-v` veritabanını siler.
