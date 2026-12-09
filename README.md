# DevPlan

[![CI](https://github.com/ABTarakanov/DevPlan/actions/workflows/ci.yml/badge.svg)](https://github.com/ABTarakanov/DevPlan/actions/workflows/ci.yml)

Внутренний сервис для наблюдения за разработкой с ИИ: актуальные проекты, планы стадий, занятость сотрудников, план / факт и ожидаемое завершение задач.

## Статус

**Этап 00 — каркас и вход:** принят (30.11.2026).
**Фикс 01.12 — второй фактор в настройках:** принят (01.12.2026).
**Этап 01 — harness MVP:** принят (01.12.2026).
**Фикс 01.12 — второй фактор выключен по умолчанию:** принят (01.12.2026).
**Этап 02 — проекты и стадии:** принят (01.12.2026).
**Этап 03 — планы:** принят (01.12.2026).
**Этап 04 — занятость:** принят (02.12.2026).
**Этап 05 — план / факт, ETA, health и алерты:** принят (02.12.2026).
**Этап 06 — отчёты и пилот:** принят (02.12.2026): P0-срез, нагрузочный тест 50×30, пилот Accounting и проверка восстановления.
**Этап 07 — деньги и стоимость:** план на согласование (04.12.2026): стоимость токенов в валюте вендора, автоматическая плановая стоимость и сверка цен перед стартом.

- ТЗ — [`docs/TZ.md`](docs/TZ.md)
- Манифест команды: как вести проекты и получать корректные планы и факты — [`docs/MANIFEST.md`](docs/MANIFEST.md)
- Контракт harness-агента — [`docs/HARNESS_CONTRACT.md`](docs/HARNESS_CONTRACT.md)
- Этап 00 — [`docs/stages/00-karkas.md`](docs/stages/00-karkas.md)
- Этап 01 — [`docs/stages/01-harness.md`](docs/stages/01-harness.md)
- Этап 02 — [`docs/stages/02-proekty-i-stadii.md`](docs/stages/02-proekty-i-stadii.md)
- Этап 03 — [`docs/stages/03-plany.md`](docs/stages/03-plany.md)
- Этап 04 — [`docs/stages/04-zanyatost.md`](docs/stages/04-zanyatost.md)
- Этап 05 — [`docs/stages/05-plan-fakt-eta.md`](docs/stages/05-plan-fakt-eta.md)
- Этап 06 — [`docs/stages/06-otchety-i-pilot.md`](docs/stages/06-otchety-i-pilot.md)
- Этап 07 — [`docs/stages/07-dengi.md`](docs/stages/07-dengi.md)
- Сверка стоимости перед стартом — [`docs/cost-reconciliation.md`](docs/cost-reconciliation.md)
- Пилот Accounting — [`docs/pilot/accounting-pilot.md`](docs/pilot/accounting-pilot.md)
- Сводка для команды перед пилотом — [`docs/pilot/team-onboarding.md`](docs/pilot/team-onboarding.md)
- Настройка второго фактора — [`docs/stages/fix-0112-2fa-nastroika.md`](docs/stages/fix-0112-2fa-nastroika.md)
- Второй фактор по умолчанию выключен — [`docs/stages/fix-0112-2fa-po-umolchaniyu.md`](docs/stages/fix-0112-2fa-po-umolchaniyu.md)
- Агент — [`agent/README.md`](agent/README.md)
- Нагрузочный стенд — [`tools/loadtest/README.md`](tools/loadtest/README.md)
- Бэкап и восстановление — [`tools/backup/README.md`](tools/backup/README.md)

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

По умолчанию второй фактор выключен: вход только по логину и паролю. Администратор может включить TOTP для всех в «Настройках → Безопасность» — тогда при входе нужен код из Яндекс Ключа, Google Authenticator или аналога. Подключённые приложения и коды восстановления при выключении сохраняются.

Порты и пароль PostgreSQL — в `.env.example`; скопируйте в `.env` и поменяйте пароль.

### Второй фактор

«Настройки → Безопасность» у администратора: переключатель второго фактора. По умолчанию выключен — вход только по логину и паролю. При включении все парольные сессии закрываются, а подключённые приложения и коды восстановления сохраняются.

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

- вход по логину и паролю; TOTP по умолчанию выключен, администратор может включить его для всех;
- роли: администратор, руководитель, тимлид, разработчик, наблюдатель;
- администратор создаёт пользователей, блокирует их и сбрасывает второй фактор;
- агент сбора: регистрация по коду, сессии/ходы, heartbeat, коммиты, офлайн-очередь, сверка с `claude-usage.ps1`;
- экран «Агенты» и счётчик агентов онлайн;
- проекты и репозитории: CRUD, участники, архив, шаблоны веток;
- стадии: создание вручную и по ветке `stage/…`/`fix/…`, статусы с историей, карточка с фактами и коммитами;
- очередь unmapped: привязка, создание стадии и игнорирование с запоминанием правила;
- планы стадий: версии, шаги, baseline, утверждение с причиной, редактирование черновика и копирование;
- занятость: присутствие, дневные агрегаты, ручные отметки, отсутствия, экран команды и карточка сотрудника; подсказка «как считается» и дисклеймер;
- план / факт по стадиям: базовый план, токены в базе плана, активные и человеко-часы, календарь, отклонения и настраиваемые пороги;
- ETA по шагам или токенам, уверенность, health, объяснение расчёта и история ежедневных снимков;
- алерты: риск, просрочка, простой стадии, офлайн агента и всплеск токенов; подтверждение и закрытие;
- «Пороги прогноза» для администратора: отклонения, риск, простой, офлайн агента и всплеск токенов;
- отчёты по проекту и сотруднику, внедрение ИИ, строка Redmine и экспорт CSV/XLSX;
- аудит действий и доступа к персональным метрикам, экран аудита;
- retention: настраиваемые сроки хранения, ручная и фоновая очистка, экран «Хранение данных»;
- обзор с реальными проектами, стадиями и unmapped, health-метриками, рисками, завершениями на неделе, перегрузкой и последними алертами;
- OpenAPI, health, миграции, Docker Compose;
- тесты бэкенда, агента и фронтенда, проверка контракта.

## Дальше

1. Этап 07 — деньги и стоимость — [план](docs/stages/07-dengi.md): справочник моделей и цен,
   автоматическая плановая стоимость, сверка цен перед стартом, план / факт и отчёты без конвертации.
   Этап нарезан на части 07.1–07.6: справочник → стоимость факта → сверка → план → UI → приёмка.
2. Пилот в команде Accounting (после этапа 07) — [план](docs/pilot/accounting-pilot.md): 2–3 разработчика, 10 рабочих дней, сверка с `claude-usage.ps1` и решение о тираже.
3. После пилота: графики план vs факт, сгорание токенов и динамика ETA; причины отклонений; внешние каналы уведомлений.
4. После пилота: производственный календарь и праздники для ETA, согласование отсутствий и ручных отметок.
