#!/usr/bin/env bash
set -Eeuo pipefail
cd "$(dirname "$0")"
mkdir -p evidence
exec > >(tee evidence/live-check.txt) 2>&1
export NO_PROXY="localhost,127.0.0.1,${NO_PROXY:-}"
export no_proxy="$NO_PROXY"
echo "=== КТ5 | $(date -Is) ==="
docker --version
docker compose version
docker compose config --quiet
docker compose ps
for i in $(seq 1 60); do
  if curl -fsS --max-time 3 http://localhost:8080/health > /dev/null; then break; fi
  sleep 2
done
curl -fi http://localhost:8080/health
echo
echo "=== Балансировка ==="
for i in {1..8}; do curl -fsS -D - -o /dev/null http://localhost:8080/health | grep -i '^x-upstream'; done
echo "=== CRUD ==="
base=http://localhost:8080/api/appointments
created=$(curl -fsS -X POST "$base" -H 'Content-Type: application/json' -d '{"doctor":"Терапевт (тест)","time":"10:00"}')
echo "$created"
id=$(printf '%s' "$created" | python3 -c 'import json,sys; print(json.load(sys.stdin)["id"])')
curl -fsS "$base/$id"; echo
curl -fsS -X PUT "$base/$id" -H 'Content-Type: application/json' -d '{"doctor":"Терапевт (тест)","time":"11:00"}'; echo
curl -fsS "$base"; echo
curl -fsS -X DELETE "$base/$id"; echo "Удаление выполнено"
echo "=== Защита и Redis ==="
curl -sS -i http://localhost:8080/admin
sleep 3
for i in $(seq 1 25); do curl -s -o /dev/null -w '%{http_code} ' http://localhost:8080/api/health; done; echo
docker compose port api 8080 || true
docker compose exec -T redis redis-cli ping
docker compose logs gateway --tail 10
sleep 3
bash check-arch.sh | tee evidence/check-arch.txt
if grep -q '\[FAIL\]' evidence/check-arch.txt; then exit 1; fi
