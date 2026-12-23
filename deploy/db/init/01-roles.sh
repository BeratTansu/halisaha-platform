#!/bin/bash
# Veritabanı ilk kez açılırken (boş volume) bir kez çalışır. Üç rol:
#   postgres        süper kullanıcı; yalnızca konteynerin içinden, kurulum ve geri yükleme için
#   halisaha_owner  tabloların sahibi; migrate ve yedek
#   halisaha_app    uygulama; satır okur ve yazar, tablo açamaz, değiştiremez, silemez
set -euo pipefail

psql -v ON_ERROR_STOP=1 --username=postgres --dbname=postgres \
    -v owner_password="${DB_OWNER_PASSWORD:?}" -v app_password="${DB_APP_PASSWORD:?}" <<'SQL'
CREATE ROLE halisaha_owner LOGIN PASSWORD :'owner_password';
CREATE ROLE halisaha_app LOGIN PASSWORD :'app_password';
SQL

bash /db/create-database.sh halisaha
