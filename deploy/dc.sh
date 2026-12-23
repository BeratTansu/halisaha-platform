#!/bin/bash
# "docker compose"un canlı dosyaları ve ayarlarıyla hâli: ./dc.sh ps · ./dc.sh logs --tail 100 api
# .env elle yazılan ayarlar, .release deploy.sh'in yazdığı çalışan sürüm.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

files=(--env-file .env)
if [[ -f .release ]]; then
    files+=(--env-file .release)
fi

exec docker compose "${files[@]}" --file compose.prod.yml "$@"
