# devops-arch — архитектура онлайн-записи к врачу (КТ5)

Продолжение КТ4: сервис CRUD записей на приём к врачу. Стек: nginx Gateway, Appointments API (.NET 8) × 2, PostgreSQL 16, Redis 7. Три уровня C4 и путь запроса — в [architecture.md](architecture.md); изображения — в [diagrams](diagrams/).

## 1. Доставка API

Образ из КТ4: `krpv100/devops-kt4-api:1.0`. Исходники API из предыдущей работы сохранены в `api-source/`. Один раз нужно собрать и опубликовать образ (если тег ещё отсутствует):

```bash
docker build -t krpv100/devops-kt4-api:1.0 api-source
docker login -u krpv100
docker push krpv100/devops-kt4-api:1.0
```

При запросе пароля вводите собственный Docker Hub access token непосредственно в Docker CLI; не сохраняйте его в репозитории. В Docker Hub в репозитории devops-kt4-api должен быть доступен публичный тег 1.0.

## 2. Запуск

В Docker Desktop включите интеграцию с Ubuntu (WSL). Остановите старую КТ4 командой `docker compose down` из её папки, чтобы освободить порт 8080.

```bash
cp .env.example .env
chmod 600 .env
nano .env
docker compose config --quiet
docker compose pull
docker compose up -d --scale api=2
docker compose ps
```

В .env замените DB_PASSWORD на собственный случайный пароль из букв и цифр. Снаружи открыт только Gateway. API скачивается из Docker Hub, а не собирается Compose.

## 3. Проверка

```bash
curl -i http://localhost:8080/health
for i in {1..8}; do curl -s -D - -o /dev/null http://localhost:8080/health | grep -i '^x-upstream'; done
curl -i -X POST http://localhost:8080/api/appointments -H 'Content-Type: application/json' -d '{"doctor":"Терапевт","time":"10:00"}'
curl http://localhost:8080/api/appointments
curl -i http://localhost:8080/admin
for i in $(seq 1 25); do curl -s -o /dev/null -w '%{http_code} ' http://localhost:8080/api/health; done; echo
docker compose port api 8080
docker compose exec -T redis redis-cli ping
docker compose logs gateway --tail 10
bash check-arch.sh
```

Должны быть видны два разных X-Upstream, HTTP 404, HTTP 429 и PONG. Для полной автоматизированной проверки с CRUD выполните `bash verify.sh`. Файл `evidence/live-check.txt` содержит вывод только после собственного реального запуска.

## 4. Остановка

```bash
docker compose down
```

Без `-v` данные PostgreSQL сохраняются. В этом проекте Redis подготовлен для будущего кэширования; текущий API КТ4 работает с PostgreSQL напрямую. Не используйте реальные медицинские данные.

## 5. Автоматическая проверка в GitHub Actions

Workflow `.github/workflows/check.yml` собирает образ API из сохранённых исходников и запускает реальные интеграционные проверки на Linux. Если добавить репозиторный GitHub Actions secret `DOCKERHUB_TOKEN` (Docker Hub токен с правом записи), workflow также публикует образ, удаляет локальную копию, скачивает его из реестра и проверяет уже скачанный образ. Без secret тест проходит с локально собранным образом; это не считается подтверждением публикации в Docker Hub. Фактические логи доступны в артефакте workflow.
