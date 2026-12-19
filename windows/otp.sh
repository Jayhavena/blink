#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
db=blink-otp-$$
mail=$db-mail
auth=$db-auth
network=$db-net
secret=$(openssl rand -hex 32)
docker network create "$network" >/dev/null
cleanup() {
    docker rm -fv "$auth" "$mail" "$db" >/dev/null 2>&1 || true
    docker network rm "$network" >/dev/null
}
trap cleanup EXIT
docker run -d --name "$db" --network "$network" -e POSTGRES_PASSWORD="$secret" postgres:16-alpine >/dev/null
docker run -d --name "$mail" --network "$network" -p 127.0.0.1::8025 axllent/mailpit:v1.24 >/dev/null
for i in {1..40}; do
    docker exec "$db" pg_isready -h 127.0.0.1 -U postgres >/dev/null && break
    sleep 1
done
docker exec "$db" psql -U postgres -c 'create schema auth; alter role postgres set search_path to auth,public;'
docker run -d --name "$auth" --network "$network" -p 127.0.0.1::9999 \
    -e GOTRUE_DB_DRIVER=postgres -e GOTRUE_DB_DATABASE_URL="postgres://postgres:$secret@$db/postgres?sslmode=disable" \
    -e GOTRUE_SITE_URL=http://localhost:3000 -e API_EXTERNAL_URL=http://localhost:9999 \
    -e GOTRUE_API_HOST=0.0.0.0 -e GOTRUE_API_PORT=9999 -e GOTRUE_JWT_SECRET="$secret" \
    -e GOTRUE_EXTERNAL_EMAIL_ENABLED=true -e GOTRUE_MAILER_AUTOCONFIRM=false \
    -e GOTRUE_SMTP_ADMIN_EMAIL=blink@example.invalid -e GOTRUE_SMTP_HOST="$mail" \
    -e GOTRUE_SMTP_PORT=1025 -e GOTRUE_SMTP_MAX_FREQUENCY=1s supabase/gotrue:v2.177.0 >/dev/null
port=$(docker port "$auth" 9999/tcp | cut -d: -f2)
for i in {1..20}; do
    if curl -fs "http://127.0.0.1:$port/health" >/dev/null; then
        BLINK_AUTH_PORT=$port BLINK_MAIL_PORT=$(docker port "$mail" 8025/tcp | cut -d: -f2) dotnet run --project Checks
        exit
    fi
    sleep 1
done
echo 'Auth startup failed'
exit 1
