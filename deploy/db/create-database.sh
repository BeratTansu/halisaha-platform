#!/bin/bash
# Boş bir veritabanı açar ve yetkileri kurar. İki yerden çağrılır, kural tek yerde: ilk kurulum ve geri yükleme.
set -euo pipefail

psql -v ON_ERROR_STOP=1 --username=postgres --dbname=postgres -v name="${1:?veritabanı adı}" <<'SQL'
CREATE DATABASE :"name" OWNER halisaha_owner;
-- Varsayılan "herkes bağlanabilir ve geçici tablo açabilir" kalkar.
REVOKE ALL ON DATABASE :"name" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"name" TO halisaha_app;
\connect :name
-- Tablolar henüz yok; sahibinin ileride açacağı her tabloya ve sayaca uygulanır, migration'ların yetki vermesi gerekmez.
ALTER DEFAULT PRIVILEGES FOR ROLE halisaha_owner IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO halisaha_app;
ALTER DEFAULT PRIVILEGES FOR ROLE halisaha_owner IN SCHEMA public
    GRANT USAGE, SELECT ON SEQUENCES TO halisaha_app;
SQL
