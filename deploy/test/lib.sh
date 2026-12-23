#!/bin/bash
# Deneme betiklerinin ortak kısmı: canlı dosyalarla, ayrı adda ve rastgele parolalarla geçici bir kurulum. Sonunda her şeyi siler.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

# Gerçek sunucuda .env vardır: orada çalışmaz. Ayrı ad da ikinci kilit: silinen volume'lar canlınınkiler olamaz.
if [[ -e .env || -e .release ]]; then
    echo "deploy/.env var: bu betik yalnızca boş bir kopyada (CI) çalışır." >&2
    exit 1
fi
export COMPOSE_PROJECT_NAME=sahayagel-test
export HTTP_PORT=18080 HTTPS_PORT=18443

failures=0

finish() {
    local status=$?
    # Compose etiketi temizlikte de ister; kurulum yarıda kaldıysa .release yoktur ve volume bir sonraki koşuya kalırdı.
    export IMAGE_TAG="${IMAGE_TAG:-$(sed -n 's/^IMAGE_TAG=//p' .release 2>/dev/null || true)}"
    export IMAGE_TAG="${IMAGE_TAG:-yok}"
    if [[ $status -ne 0 || $failures -ne 0 ]]; then
        ./dc.sh logs --tail 60 || true
    fi
    ./dc.sh --profile tools down --volumes --remove-orphans >/dev/null 2>&1 || true
    rm -rf .env .release .lock .check.log backups "${work:-/nonexistent}"
    [[ $status -eq 0 && $failures -ne 0 ]] && status=1
    exit "$status"
}
trap finish EXIT

write_env() {
    (umask 077 && sed \
        -e "s|^SITE_DOMAIN=.*|SITE_DOMAIN=localhost|" \
        -e "s|^DB_ADMIN_PASSWORD=|&$(openssl rand -hex 32)|" \
        -e "s|^DB_OWNER_PASSWORD=|&$(openssl rand -hex 32)|" \
        -e "s|^DB_APP_PASSWORD=|&$(openssl rand -hex 32)|" \
        -e "s|^JWT_SIGNING_KEY=|&$(openssl rand -base64 48)|" \
        -e "s|^EMAIL_FROM_ADDRESS=|&no-reply@example.test|" \
        -e "s|^EMAIL_SUPPORT_ADDRESS=|&support@example.test|" \
        -e "s|^SMTP_HOST=|&smtp.example.test|" \
        -e "s|^SMTP_USERNAME=|&nobody|" \
        -e "s|^SMTP_PASSWORD=|&$(openssl rand -hex 8)|" \
        .env.example > .env)
}

# check "ne beklendiği" komut…: hepsi denenir, ilk hatada durulmaz. Çıktı yalnızca hatada görünür.
check() {
    if "${@:2}" > .check.log 2>&1; then
        echo "ok    $1"
    else
        echo "HATA  $1"
        sed 's/^/      | /' .check.log | tail -n 30
        failures=$((failures + 1))
    fi
}

# --insecure: localhost'un sertifikasını Caddy kendisi üretir, kimse tanımaz. --connect-to: adres canlıdaki gibi https://localhost
# kalır, bağlantı denemenin portuna gider.
site() { curl --silent --insecure --max-time 15 --connect-to "localhost:443:127.0.0.1:$HTTPS_PORT" "$@"; }
healthy() { [[ "$(site --fail https://localhost/health)" == Healthy ]]; }
sql() { ./dc.sh exec -T db psql -v ON_ERROR_STOP=1 --no-align --tuples-only --username="$1" --dbname=halisaha --command="$2"; }
