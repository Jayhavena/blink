#!/usr/bin/env bash
# Disposable PostgreSQL + PostgREST. No external service credentials.
set -euo pipefail
cd "$(dirname "$0")"
db=blink-check-$$
api=$db-api
network=$db-net
secret=$(openssl rand -hex 32)
docker network create "$network" >/dev/null
cleanup() {
    docker rm -fv "$api" "$db" >/dev/null 2>&1 || true
    docker network rm "$network" >/dev/null
}
trap cleanup EXIT
docker run -d --name "$db" --network "$network" -e POSTGRES_PASSWORD="$secret" postgres:16-alpine >/dev/null
for i in {1..40}; do
    docker exec "$db" pg_isready -h 127.0.0.1 -U postgres >/dev/null && break
    sleep 1
done
sql() { docker exec -i "$db" psql -q -U postgres -v ON_ERROR_STOP=1; }
sql <<'SQL'
create schema auth;
create role authenticated;
create role anon;
create table auth.users(id uuid primary key);
insert into auth.users values ('11111111-1111-4111-8111-111111111111'),('22222222-2222-4222-8222-222222222222');
create function auth.uid() returns uuid language sql stable as
$$ select (current_setting('request.jwt.claims',true)::jsonb->>'sub')::uuid $$;
grant usage on schema auth to authenticated;
create publication supabase_realtime;
SQL
for migration in ../supabase/migrations/*.sql; do sql < "$migration"; done
docker run -d --name "$api" --network "$network" -p 127.0.0.1::3000 \
    -e PGRST_DB_URI="postgres://postgres:$secret@$db/postgres" \
    -e PGRST_DB_ANON_ROLE=anon -e PGRST_JWT_SECRET="$secret" postgrest/postgrest:v12.2.3 >/dev/null
port=$(docker port "$api" 3000/tcp | cut -d: -f2)
for i in {1..30}; do curl -fs "http://127.0.0.1:$port/" >/dev/null && break; sleep 1; done
BLINK_CHECK_PORT=$port BLINK_CHECK_SECRET=$secret dotnet run --project Checks
