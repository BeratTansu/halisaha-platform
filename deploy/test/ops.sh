#!/bin/bash
# Kurulum, yedek ve geri yükleme betikleri: iyi gün ve kötü gün.
#     deploy/test/ops.sh <etiket>
# Kötü günler gerçek hatalarla kurulur: migrate'i ya da açılışı bozuk imaj, yarım ve değiştirilmiş yedek dosyası.
# shellcheck disable=SC2016 # bash -c'ye giden metinler orada açılır
# shellcheck source=deploy/test/lib.sh
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
good="${1:?etiket}"
work="$(mktemp -d)"

repository="$(IMAGE_TAG=x ./dc.sh --env-file .env.example config --images 2>/dev/null | sed -n 's/:x$//p' | head -n 1 || true)"
repository="${repository:-ghcr.io/berattansu/halisaha-platform}"
# Aynı imaj, tek fark: verilen komut hata verir.
broken_image() { # etiket, bash koşulu
    docker build --quiet --tag "$repository:$1" - >/dev/null <<DOCKERFILE
FROM $repository:$good
ENTRYPOINT ["bash", "-c", "if $2; then echo bozuk >&2; exit 1; fi; exec dotnet Halisaha.Api.dll \"\$@\"", "app"]
DOCKERFILE
}

register() {
    [[ "$(site --output /dev/null --write-out '%{http_code}' --header 'Content-Type: application/json' --data \
        "{\"email\":\"$1@example.test\",\"password\":\"deneme-parolasi-1\",\"firstName\":\"Deneme\",\"lastName\":\"Oyuncu\",\"preferredPosition\":\"Forward\",\"preferredDistrictId\":15009,\"isAdult\":true}" \
        https://localhost/api/auth/register)" == 201 ]]
}
signs_in() {
    [[ "$(site --output /dev/null --write-out '%{http_code}' --header 'Content-Type: application/json' --data \
        "{\"email\":\"$1@example.test\",\"password\":\"deneme-parolasi-1\"}" https://localhost/api/auth/login)" == 200 ]]
}
api_container() { ./dc.sh ps --quiet api; }
running() { [[ "$(docker inspect --format '{{.Config.Image}}' "$(api_container)")" == "$repository:$1" ]] && healthy; }
databases() { sql postgres "SELECT string_agg(datname, ',' ORDER BY datname) FROM pg_database WHERE NOT datistemplate"; }
backups() { find backups -maxdepth 1 -name '*.age' | wc -l; }
set_recipient() { sed -i "s|^BACKUP_AGE_RECIPIENT=.*|BACKUP_AGE_RECIPIENT=$1|" .env; }

age-keygen --output "$work/key" 2>/dev/null
recipient="$(age-keygen -y "$work/key")"
write_env
set_recipient "$recipient"

# --- Kurulum ---
check "sıfırdan kurulum" ./deploy.sh "$good"
check "istenen sürüm çalışıyor" running "$good"
check "Mert kayıt oldu" register mert

before="$(api_container)"
still_the_same() { [[ "$(api_container)" == "$before" ]] && running "$good" && grep -q "IMAGE_TAG=$good$" .release; }

chmod 644 .env
check "başkalarının okuyabildiği .env ile kurulmuyor" bash -c '! ./deploy.sh "$1"' _ "$good"
chmod 600 .env
check "iki kurulum aynı anda çalışmıyor" bash -c '! flock .lock ./deploy.sh "$1"' _ "$good"

# Yedek alınamıyorsa kurulum durur; migrate'e gelinmez.
broken_image broken-migrate '[[ \"$1\" == migrate ]]'
broken_image broken-start '[[ $# -eq 0 ]]'
set_recipient ""
stops_at_backup() {
    local log
    log="$(./deploy.sh broken-start 2>&1)" && return 1
    echo "$log"
    [[ "$log" == *"DURDU (yedek)"* && "$log" != *"== Veritabanı"* ]]
}
check "yedek alınamayınca kurulum durdu" stops_at_backup
check "çalışan sürüme dokunulmadı" still_the_same
set_recipient "$recipient"

stops_at_migrate() {
    local log
    log="$(./deploy.sh broken-migrate 2>&1)" && return 1
    echo "$log"
    [[ "$log" == *"DURDU (migrate)"* && "$log" != *"== Yeni sürüm"* ]]
}
check "migrate hata verince yeni sürüm açılmadı" stops_at_migrate
check "çalışan sürüme dokunulmadı" still_the_same

goes_back() { ! ./deploy.sh broken-start; }
check "açılmayan sürüm hata verdi" goes_back
check "önceki sürüme dönüldü" running "$good"
check "kayıtlı sürüm de önceki" grep -q "IMAGE_TAG=$good$" .release

# --- Yedek ---
rm -f backups/*
touch --date '8 days ago' backups/sahayagel-20200101T000000Z.dump.age
touch --date '5 days ago' backups/sahayagel-20200104T000000Z.dump.age
mkdir "$work/remote"
sed -i "s|^BACKUP_REMOTE=.*|BACKUP_REMOTE=:local:$work/remote|" .env
check "yedek alındı" ./backup.sh
check "7 günden eskisi silindi, yenisi durdu" test "$(backups)" -eq 2
backup="$(find backups -name '*.age' -newermt '1 hour ago')"
check "dışarıya kopyalandı" cmp "$backup" "$work/remote/$(basename "$backup")"
check "yedek okunamıyor (şifreli)" test "$(head -c 21 "$backup")" = "age-encryption.org/v1"
check "yedeği yalnızca sahibi okuyabiliyor" test "$(stat --format=%a "$backup")" = 600
check "şifresiz döküm kalmadı" test -z "$(find backups -name '.working-*')"

# pg_dump "başardım" der ama dosya yarımdır (dolan disk, kopan bağlantı): docker'ın önüne dökümü kısaltan bir taklit konur.
mkdir "$work/bin"
cat > "$work/bin/docker" <<SHIM
#!/bin/bash
if [[ "\$*" == *pg_dump* ]]; then "$(command -v docker)" "\$@" | head -c 20000; else exec "$(command -v docker)" "\$@"; fi
SHIM
chmod +x "$work/bin/docker"
half_dump_is_no_backup() {
    local count
    count="$(backups)"
    ! PATH="$work/bin:$PATH" ./backup.sh && [[ "$(backups)" == "$count" ]]
}
check "yarım döküm yedek sayılmadı" half_dump_is_no_backup

fails_without_a_file() {
    local count
    count="$(backups)"
    ./dc.sh stop db
    ! ./backup.sh && [[ "$(backups)" == "$count" ]]
}
check "veritabanı kapalıyken yedek hata verdi, dosya bırakmadı" fails_without_a_file
# Yeniden başlatılır: kapanan veritabanının havuzdaki eski bağlantıları ilk isteklerde hata verir, burada denenen o değil.
./dc.sh up --detach --wait
./dc.sh restart api
./dc.sh up --detach --wait

# --- Geri yükleme ---
check "Emre yedekten sonra kayıt oldu" register emre
live_is_untouched() { [[ "$(databases)" == "halisaha,postgres" ]] && healthy && signs_in emre; }
rejects() { ! ./restore.sh "$1" < "$work/key"; }

check "deneme (--check) geçti" bash -c './restore.sh --check "$1" < "$2"' _ "$backup" "$work/key"
check "deneme canlıya dokunmadı" live_is_untouched

head -c "$(($(stat --format=%s "$backup") / 2))" "$backup" > "$work/half.age"
check "yarım dosya reddedildi" rejects "$work/half.age"
python3 - "$backup" "$work/changed.age" <<'PY'
import sys
data = bytearray(open(sys.argv[1], "rb").read())
data[len(data) // 2] ^= 1
open(sys.argv[2], "wb").write(data)
PY
check "bir biti değişmiş dosya reddedildi" rejects "$work/changed.age"
# Şifresi sağlam ama içi bozuk: hata, yan veritabanının ortasında çıkar.
age --decrypt --identity "$work/key" "$backup" > "$work/dump"
head -c "$(($(stat --format=%s "$work/dump") * 2 / 3))" "$work/dump" | age --encrypt --recipient "$recipient" > "$work/inside.age"
check "içi bozuk yedek reddedildi" rejects "$work/inside.age"
# Dosya sağlam, 81 il yerinde ama veri tutarsız: Mert'in ilçesi yok. Bir hatayı atlayıp devam eden geri yükleme, yabancı anahtarı
# eksik bir veritabanını sessizce canlı yapardı.
./dc.sh exec -T db bash /db/create-database.sh tutarsiz >/dev/null
./dc.sh exec -T db pg_restore -U halisaha_owner -d tutarsiz --no-owner < "$work/dump"
./dc.sh exec -T db psql -q -U postgres -d tutarsiz -c 'SET session_replication_role = replica; DELETE FROM "Districts" WHERE "Id" = 15009'
./dc.sh exec -T db pg_dump -U halisaha_owner -d tutarsiz -Fc | age --encrypt --recipient "$recipient" > "$work/inconsistent.age"
sql postgres 'DROP DATABASE tutarsiz'
check "tutarsız yedek reddedildi" rejects "$work/inconsistent.age"
age-keygen --output "$work/other" 2>/dev/null
check "başka anahtarla açılmadı" bash -c '! ./restore.sh "$1" < "$2"' _ "$backup" "$work/other"
check "bozuk yedeklerden sonra canlı aynı" live_is_untouched

check "geri yükleme" bash -c './restore.sh "$1" < "$2"' _ "$backup" "$work/key"
check "Mert yedekten geldi, giriş yapıyor" signs_in mert
check "Emre yok (yedekten sonra kayıt olmuştu)" bash -c "! $(declare -f site signs_in); ! signs_in emre"
check "önceki veritabanı duruyor" test "$(databases | grep -c before_restore_)" -eq 1
check "uygulamanın rolü hâlâ tablo açamıyor" bash -c '! ./dc.sh exec -T db psql -v ON_ERROR_STOP=1 -U halisaha_app -d halisaha -c "CREATE TABLE deneme (id int)"'
check "geçici tablo da açamıyor (veritabanı yetkileri de kuruldu)" \
    bash -c '! ./dc.sh exec -T db psql -v ON_ERROR_STOP=1 -U halisaha_app -d halisaha -c "CREATE TEMP TABLE deneme (id int)"'
check "uygulama yazabiliyor" register selin
