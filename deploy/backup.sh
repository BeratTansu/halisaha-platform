#!/bin/bash
# Şifreli yedek alır: deploy/backup.sh. Her gece cron, her sürümden önce deploy.sh çağırır.
# Hata olursa çıkış kodu 0 değildir ve yarım dosya kalmaz: "yedek var" sanılan bozuk dosya, hiç olmamasından kötü.
set -euo pipefail
umask 077
cd "$(dirname "${BASH_SOURCE[0]}")"

readonly keep_days=7

setting() { sed -n "s/^$1=//p" .env | tail -n 1; }
recipient="$(setting BACKUP_AGE_RECIPIENT)"
remote="$(setting BACKUP_REMOTE)"

if [[ -z "$recipient" ]]; then
    echo "YEDEK ALINMADI: .env içinde BACKUP_AGE_RECIPIENT boş (age açık anahtarı)." >&2
    exit 1
fi

mkdir -p backups
# Elektrik kesintisi gibi yarıda kalan bir koşudan şifresiz döküm kalmış olabilir.
find backups -maxdepth 1 -name '.working-*' -mmin +720 -exec rm -rf {} +
name="sahayagel-$(date -u +%Y%m%dT%H%M%SZ).dump.age"
work="$(mktemp -d backups/.working-XXXXXX)"
trap 'rm -rf "$work"' EXIT

./dc.sh exec -T db pg_dump --username=halisaha_owner --dbname=halisaha --format=custom > "$work/dump"

# Dosyanın tamamı okunabiliyor mu? Şifrelendikten sonra bakılamaz: özel anahtar bu sunucuda yok.
./dc.sh exec -T db pg_restore --file=/dev/null < "$work/dump"

age --encrypt --recipient "$recipient" --output "$work/$name" "$work/dump"
# Yerine en son konur: backups/ içinde görünen her dosya bitmiş bir yedektir.
mv "$work/$name" "backups/$name"
echo "Yedek: backups/$name ($(du -h "backups/$name" | cut -f1))"

if [[ -n "$remote" ]]; then
    rclone copyto "backups/$name" "$remote/$name"
    echo "Dışarıya kopyalandı: $remote/$name"
else
    echo "UYARI: BACKUP_REMOTE boş, yedek yalnızca bu sunucuda." >&2
fi

# Eskiler en son silinir: yeni yedek alınamadığı günlerde elde kalanlar durur. Dışarıdakileri depolama hizmetinin kuralı siler.
find backups -maxdepth 1 -name 'sahayagel-*.dump.age' -mtime "+$((keep_days - 1))" -delete
