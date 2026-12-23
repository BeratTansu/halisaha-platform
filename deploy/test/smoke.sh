#!/bin/bash
# İmaj gerçekten açılıyor mu: canlı compose ile sıfırdan kurar, siteye Caddy üzerinden bakar.
#     deploy/test/smoke.sh <etiket>
# Testler "dotnet publish" çıktısını görmez; yayımlanan sürümde sitenin boş açıldığını 23 Aralık 2026'da hiçbiri yakalamamıştı.
# shellcheck source=deploy/test/lib.sh
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
export IMAGE_TAG="${1:?etiket}"

write_env
./dc.sh up --detach --wait db
./dc.sh run --rm migrate
./dc.sh up --detach --wait

page_is_whole() {
    local html script
    html="$(site --fail https://localhost/)"
    script="$(grep -o '_framework/blazor.webassembly[^"]*js' <<<"$html")"
    [[ "$html" != *'#['* ]] && site --fail --output /dev/null --write-out '%{content_type}' "https://localhost/$script" | grep -q javascript
}
header() { site --head https://localhost/ | grep -qi "^$1:"; }
register() {
    [[ "$(site --output /dev/null --write-out '%{http_code}' --header 'Content-Type: application/json' --data \
        '{"email":"mert@example.test","password":"deneme-parolasi-1","firstName":"Mert","lastName":"Kaya","preferredPosition":"Forward","preferredDistrictId":15009,"isAdult":true}' \
        https://localhost/api/auth/register)" == 201 ]]
}
# Uygulama kapalıyken gelen istek Caddy'nin hata log'una düşer; adresin kendisi (davet ve sıfırlama anahtarı) düşmemeli.
error_log_hides_the_address() {
    ./dc.sh stop api
    site --output /dev/null https://localhost/f/GIZLI-ANAHTAR
    local log
    log="$(./dc.sh logs caddy 2>&1)"
    grep -q '"status":502' <<<"$log" && ! grep -q GIZLI-ANAHTAR <<<"$log"
}

# Reddin nedeni yetki olmalı: "veritabanına ulaşılamadı" da bir hata, ama geçer not değil.
denied() {
    local answer
    answer="$(sql halisaha_app "$1" 2>&1)" && return 1
    [[ "$answer" == *'permission denied'* || "$answer" == *'must be owner'* ]]
}
# API'nin açık bağlantıları hangi rolle?
api_uses_the_limited_role() {
    [[ "$(sql postgres "SELECT string_agg(DISTINCT usename, ',') FROM pg_stat_activity WHERE datname = 'halisaha' AND pid <> pg_backend_pid()")" == halisaha_app ]]
}
# İki ayrı ziyaretçi (kendi adresleriyle iki konteyner): biri giriş sınırını doldurur, öteki etkilenmez. İlki her istekte sahte bir
# X-Forwarded-For da yazar; ona inanılsaydı sınıra hiç gelmezdi.
visitor() { # adres, kaç istek → son cevabın kodu
    docker run --rm --network "${COMPOSE_PROJECT_NAME}_edge" --ip "$1" --entrypoint sh \
        "$(docker inspect --format '{{.Config.Image}}' "$(./dc.sh ps --quiet caddy)")" -c "
        for i in \$(seq $2); do
            curl -sk -o /dev/null -w '%{http_code}\n' -H \"X-Forwarded-For: 198.51.100.\$i\" -H 'Content-Type: application/json' \
                --connect-to localhost:443:caddy:443 -d '{\"email\":\"yok@example.test\",\"password\":\"yanlis-parola-1\"}' https://localhost/api/auth/login
        done" | tail -n 1
}
visitors_have_their_own_limit() { [[ "$(visitor 172.30.0.201 21)" == 429 && "$(visitor 172.30.0.202 1)" == 401 ]]; }

check "/health: Healthy" healthy
check "ana sayfa ve yüklediği betik geliyor" page_is_whole
check "HSTS başlığı" header strict-transport-security
check "içerik güvenliği (CSP) başlığı" header content-security-policy
check "uygulama sınırlı rolle yazabiliyor (kayıt 201)" register
check "API veritabanına yalnızca sınırlı rolle bağlı" api_uses_the_limited_role
check "o rol tablo açamıyor" denied 'CREATE TABLE deneme (id int)'
check "o rol tablo silemiyor" denied 'DROP TABLE "MvpVotes"'
check "hız sınırı ziyaretçi başına, sahte adrese inanılmıyor" visitors_have_their_own_limit
check "hata log'unda adres yok" error_log_hides_the_address
