# Стадия 00 — Каркас и вход

> **Статус:** закрыта (30.11.2026; приёмка — принято с замечаниями, major по откату БД исправлен; minor — в бэклог).
> **Ветка:** `stage/00-karkas`.
> **ТЗ:** разделы 3 (роли), 4 (рабочее место), 9 (API), 10 (НФТ), 11 (стек), 12 (этап 00); версия ТЗ 0.1.
> **Источник:** `docs/TZ.md`, этап 00; `docs/HARNESS_CONTRACT.md` — следующий этап.
> **См.** `docs/TZ.md`, `README.md`.

## Зачем и откуда

Нужен работающий каркас DevPlan, на который дальше ложатся harness-агент, проекты, планы и метрики. Без входа, ролей и контракта API нельзя безопасно принимать данные разработчиков и строить рабочее место.

## Что делаем

1. **Монорепозиторий:** `backend/`, `frontend/`, `docs/`, `docker-compose.yml`.
2. **Бэкенд:** ASP.NET Core Web API (.NET 10), EF Core + PostgreSQL, Identity, cookie-сессия, TOTP, роли, OpenAPI, health, миграции, консольная команда администратора.
3. **Фронтенд:** React 19 + React Router 8 (SSR/BFF), Mantine 9, TypeScript strict, сгенерированный клиент API, экраны входа, второго фактора, обзора, пользователей и профиля.
4. **Контракт API:** OpenAPI из бэкенда → `frontend/openapi.json` → `frontend/app/api/generated`; проверка `api:check`.
5. **Стенд:** Docker Compose (PostgreSQL + API + web), `.env.example`, README.
6. **Документы:** ТЗ, контракт harness, этот файл стадии.

Сознательно **не** входит (и куда уезжает):

- harness-агент, приём сессий, токенов и коммитов — этап 01;
- проекты, стадии, привязка веток, unmapped — этап 02;
- планы стадий и шаги — этап 03;
- занятость, ручные отметки, отсутствия — этап 04;
- план / факт, ETA, health, алерты — этап 05;
- отчёты и пилот — этап 06.

## План шагов (выполнено)

- [x] 1. Решение и структура монорепозитория, `.gitignore`, `.editorconfig`.
- [x] 2. Бэкенд: проекты Domain / Infrastructure / Api, пакеты, сборка.
- [x] 3. База: `DevPlanDbContext`, Identity-таблицы, организации, роли, миграция `InitialIdentity`.
- [x] 4. Вход: логин + пароль + TOTP, cookie, блокировка, сброс второго фактора, консольный администратор.
- [x] 5. API: `/health`, `/api/v1/auth/*`, `/api/v1/users/*`, `/api/v1/dashboard`, OpenAPI.
- [x] 6. Фронтенд: BFF, экраны входа/2FA/обзора/пользователей/профиля, меню по ролям.
- [x] 7. Контракт: генерация клиента, `api:check`.
- [x] 8. Docker Compose, README, проверка стенда.
- [x] 9. Тесты: юнит, интеграционные, фронтенд.

## Проверки

| Что | Результат |
|---|---|
| `dotnet build backend/DevPlan.slnx` | 0 ошибок, 0 предупреждений |
| `dotnet test --project tests/DevPlan.UnitTests` | 6/6 |
| `dotnet test --project tests/DevPlan.IntegrationTests` | 10/10 (PostgreSQL в Docker) |
| `npm run typecheck` | без ошибок |
| `npm run lint` | без ошибок |
| `npm run format:check` | без ошибок |
| `npm test` | 13/13 |
| `npm run build` | успешно |
| `npm run api:check` | контракт актуален |
| `docker compose up -d --build` | api, web, postgres запущены |
| `GET /health` | `Healthy` / `Healthy` |
| Вход через web | пароль → подключение TOTP → полный доступ |
| `GET /api/v1/auth/me` после 2FA | `FullAccess: true` |

## Что увидит пользователь

- экран входа;
- обязательное подключение приложения-аутентификатора при первом входе;
- обзор с карточками пользователей, проектов, стадий и агентов (пока нули для будущих этапов);
- разделы «Проекты», «Планы», «Занятость», «План / факт» — заглушки с этапами;
- «Пользователи» для администратора: список, создание, блокировка, сброс 2FA;
- «Мой профиль»: смена пароля и коды восстановления.

## Изменения БД

Миграция `20261130195911_InitialIdentity`: `organizations`, `roles`, `users`, `user_roles`, `user_claims`, `user_logins`, `user_tokens`, `role_claims`. `Down` удаляет таблицы. Данные — сид организации `DevPlan` и пяти ролей.

## Что не сделано и почему

- TOTP-политика «обязателен для всех» реализована как в Accounting: без полного входа API не пускает; отдельного отключения фактора в настройках пока нет.
- Нет сброса пароля по email — администратор создаёт пользователя с начальным паролем, пользователь меняет его в профиле.
- Нет SSO/LDAP — открытый вопрос Q-02 ТЗ.
- Нет harness-агента — этап 01.

## Риски

- `__Host-` cookie требует HTTPS в браузере; на localhost Chrome считает контекст безопасным, в корпоративной сети нужен HTTPS.
- Data Protection keys лежат в томе `dpkeys`; при потере тома все сессии станут недействительны.
- Пароль администратора задаётся при создании; его нужно сменить сразу после первого входа.

## Как откатить

- Код: удалить коммиты стадии.
- БД: `dotnet ef database update 0 --project src/DevPlan.Infrastructure --startup-project src/DevPlan.Api --connection "<строка подключения>"`. Без `--connection` design-time фабрика использует заглушку `design_time_unused` и команда не подключится — это защита от случайного отката рабочей базы. Для локального стенда: `--connection "Host=localhost;Port=5435;Database=devplan;Username=devplan;Password=devplan_dev;Gss Encryption Mode=Disable"`. Альтернатива — пересоздать базу (`docker compose down -v` уничтожит данные).

## Учёт времени

- **Claude Code:** не посчитано — скрипта замера в DevPlan пока нет (появится с этапом 01).
- **Люди:** не заполнено; пользователь может указать часы техлида и разработчика.

## Приёмка

**Вердикт независимой приёмки (30.11.2026): принято с замечаниями.** Блокеров в runtime нет; все ключевые критерии этапа 00 подтверждены.

Проверено: ветка и чистота дерева; границы этапа; сборка (0/0), юнит 6/6, интеграционные 10/10; фронт typecheck/lint/format, 13/13, build, `api:check`; вход и TOTP через API и Chrome; cookie `HttpOnly`/`Secure`/`SameSite=Strict`; 401/403 без второго фактора; 403 разработчику на `/users`; блокировка, самоблокировка, сброс 2FA; повтор TOTP; CSRF через чужой `Origin` и `Sec-Fetch-Site`; OpenAPI/Swagger; Docker build/up, `/health`; миграция `Up`/`Down` на временной БД; отсутствие host `obj`/`bin` в образе; секретов в логах и git нет.

Замечания и что с ними сделано:

| Severity | Замечание | Статус |
|---|---|---|
| **major** | Документированный откат `dotnet ef database update 0` не работает без `--connection`: design-time фабрика использует заглушку `design_time_unused` | Исправлено: команда отката в этом файле и README теперь требует `--connection`; в фабрике — комментарий и явная заглушка |
| minor | ТЗ говорит `SameSite=Lax` и CSRF-токен, фактически `SameSite=Strict` + `Origin`/`Sec-Fetch-Site`; путь `/api/v1/me` вместо `/api/v1/auth/me` | Исправлено: `docs/TZ.md` синхронизирован с реализацией |
| minor | В `ProblemDetails` нет машинного `code` | В бэклог этапа 01/контракта |
| minor | Data Protection keys без шифрования | В бэклог эксплуатации; риск описан ниже |
| minor | Нет автотестов на сброс 2FA, повтор TOTP через API, CSRF BFF, `Down` миграцию | В бэклог этапа 01 (сейчас проверено вручную) |
| nit | В OpenAPI нет `operationId` и `securitySchemes` | В бэклог контракта |
| nit | Сравнение `Origin` только по host | Исправлено: сравнение полного origin |
| nit | В `.dockerignore` нет `.env*` | Исправлено |

Повторная приёмка не требуется: major исправлен и проверен, остальные замечания — minor/nit, не блокируют этап 00.

## Найдено попутно

- `ProblemDetails`: добавить машинный `code` (`invalid_credentials`, `locked_out`, `validation_failed`) и описать в OpenAPI — этап 01/контракт.
- Data Protection: шифрование ключей сертификатом/DPAPI и ограничение доступа к тому `dpkeys` — перед production; сейчас риск локального стенда.
- Автотесты: сброс 2FA, повтор TOTP на уровне API, CSRF BFF-маршрута, `database update 0` на временной БД — этап 01.
- OpenAPI: `operationId`, cookie `securitySchemes`, ответы 401/403 — этап 01.
- Стенд: временные пользователи приёмки (`reviewadmin232630`, `reviewdev69983611`) удалены после проверки; в рабочей базе остался только `admin`.
