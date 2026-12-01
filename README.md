# DevPlan

Внутренний сервис для наблюдения за разработкой с ИИ: актуальные проекты, планы стадий, занятость сотрудников, план / факт и ожидаемое завершение задач.

## Статус

**Этап 00 — каркас и вход:** принят (30.11.2026).
**Фикс 01.12 — второй фактор в настройках:** принят (01.12.2026).
**Этап 01 — harness MVP:** реализован, ждёт приёмки (01.12.2026).
**Дальше:** этап 02 — проекты и стадии.

- ТЗ — [`docs/TZ.md`](docs/TZ.md)
- Контракт harness-агента — [`docs/HARNESS_CONTRACT.md`](docs/HARNESS_CONTRACT.md)
- Этап 00 — [`docs/stages/00-karkas.md`](docs/stages/00-karkas.md)
- Этап 01 — [`docs/stages/01-harness.md`](docs/stages/01-harness.md)
- Настройка второго фактора — [`docs/stages/fix-0112-2fa-nastroika.md`](docs/stages/fix-0112-2fa-nastroika.md)
- Агент — [`agent/README.md`](agent/README.md)

## Быстрый старт

Нужны Docker, .NET SDK 10 и Node 26.

```powershell
# 1. Стенд: PostgreSQL + API + web
docker compose up -d --build

# 2. Первый администратор (логин, имя и пароль спросит консоль)
docker compose exec api dotnet DevPlan.Api.dll users create-admin

# 3. Открыть
# web:    http://localhost:8091
# API:    http://localhost:5081/health
# Swagger: http://localhost:5081/swagger
```

По умолчанию DevPlan просит подключить приложение-аутентификатор (TOTP): Яндекс Ключ, Google Authenticator или аналог. Администратор может выключить второй фактор для всех — тогда вход только по логину и паролю (см. «Упрощённый вход»).

Порты и пароль PostgreSQL — в `.env.example`; скопируйте в `.env` и поменяйте пароль.

### Упрощённый вход

«Настройки → Безопасность» у администратора: переключатель второго фактора. Выключен — вход только по логину и паролю; при обратном включении все парольные сессии закрываются, а подключённые приложения и коды восстановления сохраняются.

Аварийно, без входа в интерфейс:

```powershell
docker compose exec api dotnet DevPlan.Api.dll security two-factor off
docker compose exec api dotnet DevPlan.Api.dll security two-factor on
```

### Агент

1. Получите одноразовый код: «Агенты» → «Получить код» или
   `docker compose exec api dotnet DevPlan.Api.dll agents enrollment admin`.
2. Скопируйте [`agent/devplan.example.yaml`](agent/devplan.example.yaml) в `devplan.yaml` и укажите репозитории.
3. Зарегистрируйте и запустите агент:

```powershell
dotnet run --project agent/src/DevPlan.Agent -- enroll --config devplan.yaml --code "dp_enroll_..."
dotnet run --project agent/src/DevPlan.Agent -- run --config devplan.yaml
dotnet run --project agent/src/DevPlan.Agent -- doctor --config devplan.yaml
```

Агент читает только метаданные Claude Code и git; промпты, код и diff не передаются. Офлайн-очередь —
`.devplan/spool.db`, токен — DPAPI. Подробности и команды — [`agent/README.md`](agent/README.md).

## Локальная разработка

```powershell
# бэкенд
cd backend
dotnet build DevPlan.slnx
dotnet test --project tests/DevPlan.UnitTests
dotnet test --project tests/DevPlan.IntegrationTests

# агент
cd ../agent
dotnet build DevPlan.Agent.slnx
dotnet test --project tests/DevPlan.Agent.Tests/DevPlan.Agent.Tests.csproj

# фронтенд
cd ../frontend
npm ci
npm run typecheck
npm run lint
npm run format:check
npm test
npm run build
npm run api:check
```

Интеграционные тесты используют PostgreSQL стенда (`localhost:5435`, база `devplan_tests`) и создают её при первом запуске.

### Контракт API

```powershell
cd frontend
npm run api:generate   # OpenAPI из бэкенда + клиент app/api/generated
npm run api:check      # сгенерированное = закоммиченное
```

### Откат БД

```powershell
cd backend
dotnet ef database update 0 --project src/DevPlan.Infrastructure --startup-project src/DevPlan.Api --connection "Host=localhost;Port=5435;Database=devplan;Username=devplan;Password=devplan_dev;Gss Encryption Mode=Disable"
```

`--connection` обязателен: без него design-time фабрика использует заглушку `design_time_unused` и команда не подключится — это защита от случайного отката рабочей базы. `docker compose down -v` тоже удалит данные.

## Что уже работает

- вход по логину и паролю, TOTP, коды восстановления; администратор может выключить TOTP для всех;
- роли: администратор, руководитель, тимлид, разработчик, наблюдатель;
- администратор создаёт пользователей, блокирует их и сбрасывает второй фактор;
- агент сбора: регистрация по коду, сессии/ходы, heartbeat, коммиты, офлайн-очередь, сверка с `claude-usage.ps1`;
- экран «Агенты» и счётчик агентов онлайн;
- обзор и заглушки будущих разделов;
- OpenAPI, health, миграции, Docker Compose;
- тесты бэкенда, агента и фронтенда, проверка контракта.

## Дальше

1. Приёмка этапа 01.
2. Этап 02 — проекты и стадии: CRUD, привязка репозиториев, распознавание веток, unmapped, коммиты.
