#!/bin/bash
# Yedekten döner. Özel anahtar (age) standart girdiden okunur, sunucuya dosya olarak konmaz.
#     deploy/restore.sh --check <yedek.dump.age> < anahtar    yalnızca dener: yanda açar, bakar, siler (ayda bir)
#     deploy/restore.sh <yedek.dump.age> < anahtar            canlıyı bu yedekle değiştirir
# Yedek her zaman önce YAN bir veritabanına açılır. Bozuk ya da yanlış yedekte canlıya hiç dokunulmaz. Değiştirirken de eski
# veritabanı silinmez, adı değişir.
set -euo pipefail
umask 077
cd "$(dirname "${BASH_SOURCE[0]}")"

check_only=false
if [[ "${1:-}" == --check ]]; then
    check_only=true
    shift
fi
if [[ $# -ne 1 ]]; then
    echo "Kullanım: deploy/restore.sh [--check] <yedek.dump.age> < özel-anahtar" >&2
    exit 2
fi
# Yol, betiğin klasörüne değil komutun yazıldığı yere göre.
file="$1"
[[ "$file" == /* ]] || file="$OLDPWD/$file"
if [[ ! -f "$file" ]]; then
    echo "Dosya yok: $1" >&2
    exit 2
fi

exec 9> .lock
if ! flock --nonblock 9; then
    echo "Başka bir kurulum ya da geri yükleme sürüyor." >&2
    exit 1
fi

stamp="$(date -u +%Y%m%d%H%M%S)"
candidate="restore_$stamp"
retired="before_restore_$stamp"
work="$(mktemp -d)"
admin() { ./dc.sh exec -T db psql -v ON_ERROR_STOP=1 --quiet --no-align --tuples-only --username=postgres --dbname="$1" --command="$2"; }

created=false
stopped=false
finish() {
    local status=$?
    rm -rf "$work"
    if $created; then
        admin postgres "DROP DATABASE IF EXISTS $candidate WITH (FORCE)" || true
    fi
    if $stopped; then
        ./dc.sh start api || true
    fi
    if [[ $status -ne 0 ]]; then
        echo "GERİ YÜKLENMEDİ. Canlı veritabanı değişmedi." >&2
    fi
    exit "$status"
}
trap finish EXIT

echo "== Şifre çözülüyor"
# Bir baytı bile değişmiş ya da yarım kalmış dosyayı age burada reddeder.
age --decrypt --identity - --output "$work/dump" "$file"

echo "== Yan veritabanına açılıyor: $candidate"
created=true
./dc.sh exec -T db bash /db/create-database.sh "$candidate" >/dev/null
./dc.sh exec -T db pg_restore --username=halisaha_owner --dbname="$candidate" --no-owner --exit-on-error --single-transaction < "$work/dump"

provinces="$(admin "$candidate" 'SELECT count(*) FROM "Provinces"')"
users="$(admin "$candidate" 'SELECT count(*) FROM "AspNetUsers"')"
matches="$(admin "$candidate" 'SELECT count(*) FROM "Matches"')"
version="$(admin "$candidate" 'SELECT max("MigrationId") FROM "__EFMigrationsHistory"')"
echo "Yedekte: $users kullanıcı, $matches maç, $provinces il, son migration $version"
if [[ "$provinces" -ne 81 ]]; then
    echo "Yedek eksik görünüyor: 81 il olmalıydı." >&2
    exit 1
fi

if $check_only; then
    echo "Tamam: yedek açılıyor. Canlıya dokunulmadı."
    exit 0
fi

echo "== Yer değiştiriliyor"
stopped=true
./dc.sh stop api
# Tek transaction: ikisi birden olur ya da hiçbiri.
./dc.sh exec -T db psql -v ON_ERROR_STOP=1 --quiet --single-transaction --username=postgres --dbname=postgres <<SQL
SELECT pg_terminate_backend(pid, 5000) FROM pg_stat_activity WHERE datname IN ('halisaha', '$candidate') \g /dev/null
ALTER DATABASE halisaha RENAME TO $retired;
ALTER DATABASE $candidate RENAME TO halisaha;
SQL
created=false
stopped=false

# Buradan sonrası yeni veritabanıyla; hata çıkarsa eskisine dönüş yolu yazılır.
trap 'rm -rf "$work"' EXIT
trap 'echo "Yedek yerine kondu ama uygulama açılmadı. Önceki veritabanı duruyor: $retired (docs/deploy.md, Geri yükleme)." >&2' ERR
# Yedek, çalışan sürümden eskiyse aradaki migration'lar uygulanır.
./dc.sh run --rm migrate
./dc.sh up --detach --wait --wait-timeout 120
echo "Tamam: canlı artık bu yedek. Önceki veritabanı duruyor: $retired"
echo "Emin olunca sil: deploy/dc.sh exec db dropdb --username=postgres $retired"
