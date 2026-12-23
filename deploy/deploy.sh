#!/bin/bash
# Yeni sürümü kurar: deploy/deploy.sh <etiket>. Etiket, CI'ın yayımladığı commit'in tam SHA'sı. Eski sürüme dönmek de aynı komut.
# Sıra: imaj → yedek → migrate → yeni sürüm. Bir adım hata verirse sonraki başlamaz ve çalışan sürüm çalışmaya devam eder.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

if [[ ! "${1:-}" =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$ ]]; then
    echo "Kullanım: deploy/deploy.sh <etiket>" >&2
    exit 2
fi
if [[ ! -f .env ]]; then
    echo "deploy/.env yok: .env.example'ı kopyala ve doldur." >&2
    exit 2
fi
if [[ "$(stat --format=%a .env)" != 600 ]]; then
    echo "deploy/.env başkalarına açık: chmod 600 deploy/.env" >&2
    exit 2
fi

# İki kurulum ya da kurulum ile geri yükleme aynı anda çalışmasın.
exec 9> .lock
if ! flock --nonblock 9; then
    echo "Başka bir kurulum ya da geri yükleme sürüyor." >&2
    exit 1
fi

previous="$(sed -n 's/^IMAGE_TAG=//p' .release 2>/dev/null || true)"
export IMAGE_TAG="$1"
step="ayarlar"
trap 'echo "DURDU ($step). Çalışan sürüm: ${previous:-yok}." >&2' ERR

./dc.sh config --quiet

step="imaj"
echo "== İmaj: $IMAGE_TAG"
# Çıktı önce değişkene: erken kapanan bir boru docker'ı öldürür ve kurulum ara sıra sebepsiz durur (denemede görüldü).
images="$(./dc.sh config --images)"
image="$(grep ":$IMAGE_TAG\$" <<<"$images" | sort --unique)"
# Etiket bir commit'tir, içeriği değişmez: yereldeyse yeniden indirilmez.
docker image inspect "$image" >/dev/null 2>&1 || docker pull --quiet "$image"

step="yedek"
echo "== Yedek"
./dc.sh up --detach --wait db
./backup.sh

step="migrate"
echo "== Veritabanı"
./dc.sh run --rm migrate

step="yeni sürüm"
echo "== Yeni sürüm"
trap - ERR
if ! ./dc.sh up --detach --wait --wait-timeout 120; then
    echo "YENİ SÜRÜM SAĞLIKLI AÇILMADI. Son satırları:" >&2
    ./dc.sh logs --tail 40 api >&2 || true
    if [[ -n "$previous" ]]; then
        echo "Önceki sürüme dönülüyor: $previous" >&2
        IMAGE_TAG="$previous" ./dc.sh up --detach --wait --wait-timeout 120
    fi
    exit 1
fi

# Elle çağrılan ./dc.sh ve sunucunun gece yedeği çalışan sürümü buradan bilir.
printf '# deploy.sh yazar.\nIMAGE_TAG=%s\n' "$IMAGE_TAG" > .release.new
mv .release.new .release

# Caddyfile klasörden okunur; değiştiyse çalışan Caddy'ye söylenir. Bozuksa eskisiyle devam eder ve hata burada görünür.
if ! ./dc.sh exec -T caddy caddy reload --config /etc/caddy/Caddyfile; then
    echo "Sürüm $IMAGE_TAG çalışıyor ama Caddyfile kabul edilmedi: site eski Caddy ayarıyla devam ediyor." >&2
    exit 1
fi

echo "Tamam: $IMAGE_TAG çalışıyor (önceki: ${previous:-yok})."
