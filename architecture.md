# Архитектура: сервис онлайн-записи к врачу

## 1. Что делает система

Сервис помогает пациенту создавать, просматривать, переносить и отменять записи к врачу. API хранит имя врача и время приёма в PostgreSQL. В учебной работе используются только вымышленные записи, без персональных медицинских данных.

**Основной сценарий:** пациент отправляет запрос на список записей; Gateway передаёт его одной из двух реплик API, API читает общую базу и возвращает JSON.

## 2. C4 Level 1 — Context

```mermaid
C4Context
  title Уровень 1. Context — онлайн-запись к врачу
  Person(patient, "Пациент", "Создаёт и изменяет записи на приём")
  System(booking, "Сервис онлайн-записи к врачу", "Хранит записи и предоставляет API")
  System_Ext(notify, "Сервис уведомлений", "Напоминания о приёме (план)")
  Rel(patient, booking, "Управляет записями", "HTTP")
  Rel(booking, notify, "Планируемые напоминания", "HTTPS")
  UpdateLayoutConfig($c4ShapeInRow="2", $c4BoundaryInRow="1")
```

Внешние уведомления — будущая интеграция; в текущей лабораторной работе не реализованы.

## 3. C4 Level 2 — Container

```mermaid
C4Container
  title Уровень 2. Container — онлайн-запись к врачу
  Person(patient, "Пациент")
  System_Boundary(booking, "Сервис онлайн-записи к врачу") {
    Container(gw, "API Gateway", "nginx 1.27", "Единая точка входа, маршруты, лимит, балансировка")
    Container(api, "Appointments API", ".NET 8; 2 реплики", "CRUD записей к врачу")
    ContainerDb(db, "PostgreSQL", "postgres:16", "Общая таблица appointments")
    ContainerDb(cache, "Redis", "redis:7-alpine", "Готов к подключению кэша")
  }
  Rel(patient, gw, "Запросы", "HTTP :8080")
  Rel(gw, api, "Проксирует /api/* и /health", "HTTP :8080")
  Rel(api, db, "Читает и записывает", "TCP :5432")
  Rel(api, cache, "Будущий кэш; REDIS задан", "TCP :6379")
  UpdateLayoutConfig($c4ShapeInRow="2", $c4BoundaryInRow="1")
```

Gateway подключён к frontend и backend. API, PostgreSQL и Redis подключены только к backend (internal: true). Две реплики одного API работают с общей базой. Redis запущен, но текущий код КТ4 не обращается к нему.

## 4. C4 Level 3 — Component (Appointments API)

```mermaid
C4Component
  title Уровень 3. Component — Appointments API
  Container(gw, "API Gateway", "nginx")
  Container_Boundary(api, "Appointments API (.NET 8)") {
    Component(ep, "Endpoints", "Minimal API, C#", "Маршруты /health и /appointments")
    Component(svc, "Обработчики записей", "C#", "CRUD, HTTP-коды и модели Appointment")
    Component(repo, "Доступ к данным", "Npgsql", "Параметризованные SQL-команды")
    Component(cache, "CacheService (план)", "Redis client", "Кэш списка записей в будущем")
  }
  ContainerDb(db, "PostgreSQL", "postgres:16")
  ContainerDb(redis, "Redis", "redis:7-alpine")
  Rel(gw, ep, "HTTP-запросы", "HTTP :8080")
  Rel(ep, svc, "Вызывает обработчики", "C#")
  Rel(svc, repo, "Запросы CRUD", "C#")
  Rel(repo, db, "SQL", "TCP :5432")
  Rel(svc, cache, "Будущий кэш", "C#")
  Rel(cache, redis, "Будущие GET/SET", "TCP :6379")
  UpdateLayoutConfig($c4ShapeInRow="2", $c4BoundaryInRow="1")
```

Компоненты Endpoints, обработчики и Npgsql логически выделены внутри Program.cs, а не отдельные сервисы. CacheService обозначен как проектное расширение, а не реализованный класс.

## 5. Путь запроса

```mermaid
sequenceDiagram
  actor P as Пациент
  participant G as Gateway (nginx)
  participant A as Appointments API
  participant D as PostgreSQL
  P->>G: GET /api/appointments
  G->>A: GET /appointments
  A->>D: SELECT id, doctor, appointment_time
  D-->>A: Строки записей
  A-->>G: 200 JSON
  G-->>P: 200 JSON + X-Upstream
```

Фактический путь соответствует коду КТ4. После реализации кэша API сначала проверит Redis, а при промахе запросит PostgreSQL и сохранит результат с коротким TTL; после изменения записи кэш нужно инвалидировать.

## 6. Роли компонентов

| Компонент | Технология | Роль |
|---|---|---|
| API Gateway | nginx 1.27 | Внешний порт 8080, маршрутизация, балансировка двух реплик, лимит 5 запросов/с |
| Appointments API | .NET 8, Npgsql | CRUD записей, образ Docker Hub с тегом 1.0 |
| PostgreSQL | postgres:16 | Общая база app, таблица appointments, постоянный volume db_data |
| Redis | redis:7-alpine | Подготовленный компонент кэша, 64 МБ, вытеснение allkeys-lru, проверка PONG |

## 7. Почему Redis

Список записей и свободных интервалов можно читать чаще, чем изменять. Redis подходит для короткого кэширования таких запросов и снижает нагрузку на PostgreSQL. Основной источник данных остаётся PostgreSQL, поскольку записи должны сохраняться. RabbitMQ нужен преимущественно для фоновых задач, а MinIO — для файлов; в текущей версии их нет. Реализация самого кэширования оставлена на финальный проект, как и в методических указаниях.

## 8. Безопасность

- Снаружи доступен только Gateway на TCP 8080; API, PostgreSQL и Redis изолированы сетью backend.
- Пароль базы задаётся в локальном .env. Файл игнорируется Git; в репозитории только пример.
- Лимит 5 запросов/с с burst=10 возвращает HTTP 429 при перегрузке; прочие внешние маршруты возвращают 404.
- SQL-запросы параметризованы; Gateway скрывает версию nginx и добавляет идентификатор запроса.
- Для реального медицинского сервиса дополнительно потребуются TLS, аутентификация, разграничение доступа и защита персональных данных.
