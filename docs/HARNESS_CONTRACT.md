# DevPlan — контракт harness-агента

> **Версия:** 1.0 (черновик), 30.11.2026.
> **Статус:** согласуется вместе с [`TZ.md`](TZ.md).
> **Назначение:** описать, как harness-агент разработчика собирает метаданные и отправляет их в DevPlan, какие события принимает сервис, как обеспечиваются идемпотентность, офлайн-работа и приватность.
> **Область:** Claude Code и OpenCode на Windows — первые адаптеры. Контракт не зависит от инструмента: другие адаптеры (Cursor, Codex, Copilot) реализуют те же события.

---

## 1. Схема взаимодействия

```mermaid
sequenceDiagram
  participant Dev as Разработчик
  participant CC as Claude Code
  participant Ag as DevPlan Agent
  participant API as Ingestion API
  participant DB as PostgreSQL

  Dev->>Ag: установка и одноразовый код
  Ag->>API: POST /ingest/v1/enroll
  API-->>Ag: agent_token + config
  loop Работа
    CC->>Ag: JSONL журнал (чтение файла)
    Ag->>Ag: нормализация ходов, токенов, веток
    Ag->>API: POST /ingest/v1/batches (heartbeat, snapshots, commits)
    API->>DB: идемпотентная запись
    API-->>Ag: 202 accepted/duplicates/rejected
  end
```

Агент работает в фоне, не принимает входящие соединения и не управляет Claude Code. Все данные передаются по HTTPS.

---

## 2. Транспорт и аутентификация

- База: `https://<devplan-host>`.
- Формат: JSON UTF-8, время — RFC 3339 UTC (`2026-11-30T12:00:00Z`).
- Агент: `Authorization: Bearer <agent_token>`.
- Сжатие: `Content-Encoding: gzip` опционально.
- Версия API: `/ingest/v1`.
- Максимальный размер батча: 500 событий, 1 МБ (без сжатия).
- Таймаут запроса: 30 с; рекомендуемый таймаут агента — 60 с.

Токен агента:

- выдаётся один раз при регистрации;
- хранится только в виде хеша на сервере;
- хранится на клиенте в защищённом хранилище ОС (DPAPI/Keychain), не в открытом YAML;
- имеет scopes `ingest:write`, `config:read`;
- отзывается администратором; после отзыва агент получает 401 и требует повторной регистрации.

---

## 3. Регистрация агента

### 3.1. Одноразовый код

Администратор или сам разработчик создаёт устройство в интерфейсе DevPlan. Сервер выдаёт код вида `dp_enroll_<random>` сроком 15 минут, одноразовый.

### 3.2. Запрос

```http
POST /ingest/v1/enroll
Content-Type: application/json
```

```json
{
  "enrollment_token": "dp_enroll_7f3c9a2e...",
  "machine_id": "9f2c7a1e-4b6d-4f0a-9c1e-2d3b4a5c6d7e",
  "machine_name": "DESKTOP-01",
  "os": "Windows 11 23H2",
  "agent_version": "0.1.0",
  "timezone": "Europe/Moscow"
}
```

### 3.3. Ответ `201 Created`

```json
{
  "agent_id": "agt_01J8Z3K4M5N6P7Q8R9S0T1U2V3",
  "agent_token": "dp_agent_9a8b7c6d5e4f...",
  "token_expires_at": "2027-11-30T00:00:00Z",
  "config": {
    "schema_version": "1.0",
    "heartbeat_interval_seconds": 60,
    "snapshot_interval_seconds": 300,
    "idle_gap_seconds": 300,
    "break_gap_seconds": 1800,
    "batch_max_events": 500,
    "batch_max_bytes": 1048576,
    "privacy": {
      "send_commit_subject": true,
      "send_commit_author": true,
      "send_tool_names": false
    },
    "projects": [
      {
        "project_key": "accounting",
        "repository_url": "https://git.rscloud.ru/rbcode/rbcode-accounting.git",
        "stage_pattern": "^stage/(?<key>[0-9]+[a-z]?)-",
        "fix_pattern": "^fix/(?<key>.+)$"
      }
    ],
    "server_time": "2026-11-30T12:00:00Z"
  }
}
```

Повторное использование кода — `409 Conflict`. Просроченный код — `410 Gone`.

---

## 4. Конфигурация

### 4.1. Запрос

```http
GET /ingest/v1/config
Authorization: Bearer dp_agent_...
```

### 4.2. Ответ `200 OK`

```json
{
  "schema_version": "1.0",
  "agent_id": "agt_01J8Z3K4M5N6P7Q8R9S0T1U2V3",
  "heartbeat_interval_seconds": 60,
  "snapshot_interval_seconds": 300,
  "idle_gap_seconds": 300,
  "break_gap_seconds": 1800,
  "batch_max_events": 500,
  "batch_max_bytes": 1048576,
  "min_agent_version": "0.1.0",
  "privacy": {
    "send_commit_subject": true,
    "send_commit_author": true,
    "send_tool_names": false
  },
  "projects": [
    {
      "project_key": "accounting",
      "repository_url": "https://git.rscloud.ru/rbcode/rbcode-accounting.git",
      "stage_pattern": "^stage/(?<key>[0-9]+[a-z]?)-",
      "fix_pattern": "^fix/(?<key>.+)$"
    }
  ],
  "server_time": "2026-11-30T12:00:00Z"
}
```

Правила:

- агент перечитывает конфигурацию при старте и раз в час;
- при изменении порогов новые значения применяются к новым ходам; старые данные не пересчитываются;
- `min_agent_version` выше текущей — агент показывает предупреждение и продолжает отправку, если сервер не требует обновление;
- локальные пути к репозиториям в конфигурации сервера не хранятся: сопоставление пути и `repository_url` задаётся в локальном `devplan.yaml`.

---

## 5. Батч событий

### 5.1. Запрос

```http
POST /ingest/v1/batches
Authorization: Bearer dp_agent_...
Content-Type: application/json
```

```json
{
  "schema_version": "1.0",
  "batch_id": "01J8Z4A1B2C3D4E5F6G7H8J9K0",
  "agent_id": "agt_01J8Z3K4M5N6P7Q8R9S0T1U2V3",
  "sent_at": "2026-11-30T12:00:05Z",
  "events": [
    {
      "event_id": "01J8Z4A1B2C3D4E5F6G7H8J9K1",
      "type": "agent.heartbeat",
      "occurred_at": "2026-11-30T12:00:00Z",
      "payload": {}
    }
  ]
}
```

### 5.2. Ответ `202 Accepted`

```json
{
  "batch_id": "01J8Z4A1B2C3D4E5F6G7H8J9K0",
  "received_at": "2026-11-30T12:00:06Z",
  "accepted": 3,
  "duplicates": 1,
  "rejected": [
    {
      "event_id": "01J8Z4A1B2C3D4E5F6G7H8J9K9",
      "code": "VALIDATION",
      "message": "ended_at раньше started_at"
    }
  ],
  "server_time": "2026-11-30T12:00:06Z"
}
```

Правила:

- `202` — батч принят, часть событий может быть отклонена; отклонённые перечислены;
- `400` — невалидный JSON/конверт;
- `401` — токен недействителен;
- `403` — нет scope;
- `413` — больше лимита;
- `422` — неподдерживаемая версия схемы или обязательное поле отсутствует у всех событий;
- `429` — rate limit, есть `Retry-After`;
- `500/503` — временная ошибка, повторить.

Батч идемпотентен по `batch_id`: повтор в течение 24 часов возвращает тот же результат.

---

## 6. Конверт события

```json
{
  "event_id": "01J8Z4A1B2C3D4E5F6G7H8J9K1",
  "type": "session.snapshot",
  "occurred_at": "2026-11-30T12:00:00Z",
  "payload": {}
}
```

| Поле | Тип | Обязательно | Описание |
|---|---|---|---|
| `event_id` | string (UUIDv7) | да | Уникален в рамках агента; ключ идемпотентности |
| `type` | enum | да | Тип события (раздел 7) |
| `occurred_at` | string (RFC 3339) | да | Когда событие произошло |
| `payload` | object | да | Тело события |

Сервер игнорирует неизвестные поля — это позволяет добавлять данные без ломающих изменений. Агент обязан валидировать обязательные поля до отправки.

---

## 7. Типы событий

### 7.1. `agent.heartbeat`

**Когда:** каждые 60 секунд, пока агент запущен; каждые 5 минут в простое.

```json
{
  "agent_version": "0.1.0",
  "status": "active",
  "current_project_key": "accounting",
  "current_branch": "stage/02c-pechatnye-formy",
  "current_session_id": "63c219b2-274b-4ca7-87cb-6135d6389b33",
  "queue_size": 0,
  "last_event_at": "2026-11-30T11:59:58Z",
  "clock_skew_ms": 120
}
```

| Поле | Тип | Описание |
|---|---|---|
| `status` | enum | `active`, `idle`, `paused`, `error` |
| `current_project_key` | string/null | Проект текущей активности |
| `current_branch` | string/null | Ветка текущей активности |
| `current_session_id` | string/null | Сессия Claude Code |
| `queue_size` | integer | Сколько батчей в локальной очереди |
| `last_event_at` | string/null | Время последнего собранного события |
| `clock_skew_ms` | integer | Оценка расхождения часов |

Heartbeat обновляет `agents.last_seen_at` и `agents.last_heartbeat_at`; в `work_turns` не пишется.

### 7.2. `session.snapshot`

**Когда:** при старте сессии, при завершении хода, каждые 5 минут активной работы, при завершении сессии (`is_final = true`).

Снимок содержит нормализованные ходы. Сервер вычисляет сессии, дневные агрегаты и метрики.

```json
{
  "session_id": "63c219b2-274b-4ca7-87cb-6135d6389b33",
  "external_session_id": "63c219b2-274b-4ca7-87cb-6135d6389b33",
  "project_key": "accounting",
  "repository_url": "https://git.rscloud.ru/rbcode/rbcode-accounting.git",
  "started_at": "2026-11-30T17:45:09Z",
  "ended_at": "2026-11-30T21:46:00Z",
  "timezone": "Europe/Moscow",
  "revision": 7,
  "is_final": true,
  "agent_version": "0.1.0",
  "totals": {
    "turns": 9,
    "active_seconds": 5280.0,
    "wait_seconds": 4140.0,
    "break_seconds": 4920.0,
    "tokens": {
      "input": 698,
      "output": 216659,
      "cache_creation": 988100,
      "cache_read": 83041910
    },
    "subagent_tokens": {
      "input": 0,
      "output": 0,
      "cache_creation": 0,
      "cache_read": 4494420
    }
  },
  "models": [
    {
      "model": "claude-sonnet-4-5",
      "turns": 9,
      "tokens": {
        "input": 698,
        "output": 216659,
        "cache_creation": 988100,
        "cache_read": 83041910
      }
    }
  ],
  "turns": [
    {
      "turn_id": "01J8Z4B2C3D4E5F6G7H8J9K0L1",
      "seq": 1,
      "started_at": "2026-11-30T17:45:09Z",
      "ended_at": "2026-11-30T18:02:04Z",
      "branch": "stage/02c-pechatnye-formy",
      "stage_key": "02c",
      "model": "claude-sonnet-4-5",
      "is_subagent": false,
      "active_seconds": 414.0,
      "wait_seconds": 600.0,
      "break_seconds": 0.0,
      "tokens": {
        "input": 10,
        "output": 1200,
        "cache_creation": 5000,
        "cache_read": 10000
      },
      "tool_calls": 12,
      "tool_names": ["Read", "Edit", "Bash"]
    }
  ]
}
```

Обязательные поля:

| Поле | Тип | Описание |
|---|---|---|
| `session_id` | string | Идентификатор сессии Claude Code |
| `project_key` | string | Ключ проекта из конфигурации |
| `repository_url` | string | Нормализованный URL без учётных данных |
| `started_at` | string | Начало сессии |
| `ended_at` | string | Конец сессии или последнее событие снимка |
| `timezone` | string | IANA timezone разработчика |
| `revision` | integer | Растёт с каждым снимком; сервер хранит максимальную |
| `is_final` | boolean | Финальный снимок |
| `totals` | object | Итоги по сессии |
| `turns` | array | Ходы |

Поля хода:

| Поле | Тип | Описание |
|---|---|---|
| `turn_id` | string | UUID хода, стабильный между снимками |
| `seq` | integer | Порядковый номер в сессии |
| `started_at` | string | Время человеческого промпта |
| `ended_at` | string | Последнее действие Claude в ответ |
| `branch` | string/null | Git-ветка; `null`, если нет |
| `stage_key` | string/null | Ключ стадии, если агент смог определить |
| `model` | string | Модель ответа |
| `is_subagent` | boolean | Ход субагента |
| `active_seconds` | number | Активное время ИИ по порогу `idle_gap` |
| `wait_seconds` | number | Ожидание внутри хода (≤ `break_gap`) |
| `break_seconds` | number | Перерыв внутри хода (> `break_gap`) |
| `tokens` | object | Токены хода |
| `tool_calls` | integer | Количество вызовов инструментов |
| `tool_names` | array/null | Имена инструментов, если разрешено политикой |

Правила:

- `turn_id` не меняется при повторных снимках;
- `active_seconds + wait_seconds + break_seconds ≤ (ended_at − started_at) + 1`;
- `tokens.* ≥ 0`;
- `ended_at ≥ started_at`;
- сервер принимает снимок с `revision` больше текущего; меньший или равный — `duplicate`;
- если сессия не финальная, сервер может обновлять агрегаты; финальный снимок закрывает сессию;
- ходы с `is_subagent = true` не входят в «ходы человека», но входят в токены и активное время сессии с пометкой.

Дополнительно агент может передать `branch_tokens` — суммы токенов по веткам (`branch`, `tokens`, `subagent_tokens`).
Поле необязательное (старые агенты его не присылают); сервер использует его для точной сверки по ветке, иначе
считает токены по ходам. `wait_before_seconds`/`break_before_seconds` в ходе — пауза перед ходом, отнесённая
к ветке этого хода, как в `claude-usage.ps1`.

### 7.3. `commit.created`

**Когда:** агент обнаружил новый коммит в настроенном репозитории.

```json
{
  "sha": "56df80e9a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6",
  "short_sha": "56df80e",
  "project_key": "accounting",
  "repository_url": "https://git.rscloud.ru/rbcode/rbcode-accounting.git",
  "branch": "stage/02c-pechatnye-formy",
  "committed_at": "2026-11-30T21:40:00Z",
  "author_email": "developer@example.com",
  "subject": "Стадия 02c: Печатные формы",
  "files_changed": 12,
  "insertions": 340,
  "deletions": 20
}
```

Правила:

- `sha` уникален в проекте; повтор — `duplicate`;
- `subject` передаётся только при `privacy.send_commit_subject = true`;
- `author_email` — только при `privacy.send_commit_author = true`; иначе сервер привязывает коммит к владельцу агента;
- тело коммита, diff и список файлов не передаются; `files_changed`, `insertions`, `deletions` — агрегаты;
- ветка может быть `null` (detached HEAD), тогда стадия определяется по последней известной ветке или `unmapped`.

### 7.4. `stage.detected`

**Когда:** агент определил стадию по ветке; необязательное событие для диагностики.

```json
{
  "project_key": "accounting",
  "branch": "stage/02c-pechatnye-formy",
  "pattern": "stage",
  "stage_key": "02c",
  "confidence": "high"
}
```

Сервер всё равно пересчитывает привязку по своим правилам; событие помогает объяснить, почему агент выбрал стадию.

### 7.5. `agent.error`

**Когда:** агент не смог прочитать журнал, отправить батч или обнаружил проблему.

```json
{
  "code": "JOURNAL_PARSE_ERROR",
  "message": "Не удалось разобрать 3 строки журнала",
  "retryable": false,
  "context": {
    "journal": "journal-1",
    "line": 123
  }
}
```

Правила:

- `message` не содержит путей, промптов и кода;
- `context` — только технические идентификаторы;
- ошибки видны администратору и владельцу агента;
- повторяющиеся ошибки группируются.

### 7.6. `usage.reconciled`

**Когда:** агент по расписанию (раз в сутки) присылает локальные итоги для сверки с сервером.

```json
{
  "date": "2026-11-30",
  "project_key": "accounting",
  "branch": "stage/02c-pechatnye-formy",
  "source": "devplan-agent",
  "totals": {
    "sessions": 2,
    "turns": 9,
    "active_seconds": 5280.0,
    "tokens": {
      "input": 698,
      "output": 216659,
      "cache_creation": 988100,
      "cache_read": 83041910
    }
  }
}
```

Сервер сравнивает с `daily_metrics` и показывает расхождение в отчёте сверки. Автоматической правки нет.

---

## 8. Идемпотентность и конфликты

| Сущность | Ключ | Правило |
|---|---|---|
| Батч | `batch_id` | Повтор в течение 24 ч возвращает тот же результат |
| Событие | `(agent_id, event_id)` | Повтор — `duplicate`, без записи |
| Снимок сессии | `(agent_id, session_id)` + `revision` | Хранится максимальная ревизия; меньшая — `duplicate` |
| Ход | `(session_id, turn_id)` | Повтор — `duplicate`; изменение хода — новая ревизия снимка |
| Коммит | `(project_id, sha)` | Повтор — `duplicate` |
| Heartbeat | `(agent_id, occurred_at)` | Не хранится как событие; обновляет `last_seen_at` |

Конфликты:

- снимок с меньшей ревизией не затирает больший;
- снимок с той же ревизией, но другим содержимым — `409 Conflict`, событие отклоняется, в `agent.error` пишется предупреждение;
- коммит с тем же SHA, но другим проектом — разные записи (редкий случай смены remote);
- если сессия уже финальная, новый снимок с большей ревизией принимается, но помечается `late_update` и попадает в аудит.

---

## 9. Повторные попытки и офлайн-буфер

### 9.1. Политика повторов

| Ответ | Действие |
|---|---|
| Сеть, таймаут, 408, 429, 500, 502, 503, 504 | Повторить с экспоненциальной задержкой |
| 400, 401, 403, 404, 409, 410, 413, 422 | Не повторять; записать ошибку; для 401 — требовать повторную регистрацию |
| 202 | Удалить батч из очереди |

Задержка: 1, 2, 4, 8, 16, 32, 64, 128, 256, 300 секунд; джиттер ±20%; `Retry-After` имеет приоритет.

### 9.2. Локальный буфер

SQLite, таблица `outbox`:

| Поле | Описание |
|---|---|
| `id` | Локальный идентификатор |
| `batch_id` | UUID батча |
| `payload` | JSON батча |
| `attempts` | Число попыток |
| `next_attempt_at` | Когда отправлять |
| `created_at` | Когда создан |
| `last_error` | Последняя ошибка (без содержимого) |

Правила:

- максимум 100 МБ или 30 дней; при переполнении удаляются самые старые батчи, в `agent.error` пишется предупреждение;
- батч удаляется после `202`;
- порядок батчей не гарантируется; сервер идемпотентен;
- при старте агент отправляет накопленное до чтения новых журналов, но не блокирует сбор.

### 9.3. Контрольные точки

SQLite, таблица `checkpoints`:

| Поле | Описание |
|---|---|
| `file_path_hash` | Хеш пути к журналу (путь не отправляется) |
| `offset` | Позиция в файле |
| `mtime` | Время изменения |
| `session_id` | Сессия |
| `updated_at` | Когда обновлено |

Если файл изменился, но `offset` больше размера — файл пересоздан, читаем с начала и дедуплицируем по `turn_id`.

---

## 10. Приватность

### 10.1. Что агент **никогда** не отправляет

- текст промптов и ответов;
- код, diff, patch, содержимое файлов;
- имена файлов и пути (кроме локального хранения);
- переменные окружения, токены, ключи, cookie;
- URL с учётными данными;
- вывод инструментов и результаты команд;
- историю буфера обмена и экран.

### 10.2. Что отправляет

- временные метки и длительности;
- количество ходов, токенов, инструментов;
- названия моделей;
- ветки, ключи стадий, ключи проектов;
- SHA коммитов, subject (опционально), автора (опционально), агрегаты изменений;
- версию агента и ОС;
- технические ошибки без содержимого.

### 10.3. Политика организации

Настройки в конфигурации:

| Настройка | По умолчанию | Что делает |
|---|---|---|
| `send_commit_subject` | `true` | Передавать первую строку сообщения коммита |
| `send_commit_author` | `true` | Передавать email автора коммита |
| `send_tool_names` | `false` | Передавать имена инструментов (Read, Edit, Bash) |

При отключении полей сервер работает без них: коммит привязывается к владельцу агента, инструменты не детализируются.

### 10.4. Проверка

- Автоматический тест: сериализованный payload не содержит запрещённых полей и ключей.
- Ревью: перед релизом агента — проверка кода сериализации.
- Логи агента: только коды ошибок и счётчики; ротация 7 дней.
- Сервер: логи запросов без тел; доступ к телам — только у администратора и только при инциденте.

---

## 11. Время и часовые пояса

- Все метки — UTC.
- Агент передаёт IANA timezone разработчика (`Europe/Moscow`).
- День для агрегатов — в часовом поясе пользователя.
- Ход, пересекающий полночь, относится к дню начала хода.
- `clock_skew_ms` в heartbeat: если |skew| > 5 минут, сервер помечает данные `clock_skew` и показывает предупреждение.
- Сервер возвращает `server_time`; агент может использовать его для диагностики, но не меняет системные часы.

---

## 12. Сверка с `claude-usage.ps1`

### 12.1. Правила

- Сверка — по одной ветке и периоду.
- Источник истины для MVP — скрипт Accounting.
- Агент повторяет его алгоритм:

  - человеческий промпт: `type = user`, не `isMeta`, не `isCompactSummary`, не `isSidechain`; строка или части с `text`/`image`, без `tool_result`; исключить `local-command-stdout`, `local-command-caveat`, `local-command-stderr`;
  - ход: от промпта до последнего события перед следующим промптом;
  - пауза ≤ `idle_gap` — активное время; `idle_gap < пауза ≤ break_gap` — ожидание; > `break_gap` — перерыв;
  - токены: `type = assistant`, есть `usage`, `model != <synthetic>`; ключ `message.id|requestId`; при повторе — максимум `output_tokens`;
  - субагент: файл в `subagents` или `isSidechain = true`;
  - ветка: `gitBranch`; пусто — `(нет ветки)`;
  - фильтр по `cwd`: путь репозитория или вложенный.

### 12.2. Допуски

| Метрика | Допуск |
|---|---|
| Сессии | 0 |
| Ходы | 0 |
| Токены | 0 (точное совпадение) |
| Активное время | ≤ 2% |
| Ожидание | ≤ 2% |
| Перерывы | ≤ 2% |

### 12.3. Команда

```text
devplan reconcile --branch stage/02c-pechatnye-formy --from 2026-11-25 --to 2026-11-30
```

Вывод:

```text
Период: 25.11.2026–30.11.2026, ветка stage/02c-pechatnye-formy
Метрика          Локально        Сервер          Разница
Сессии           2               2               0
Ходы             9               9               0
Токены           83 145 367      83 145 367      0
Активное время   1 ч 28 мин      1 ч 28 мин      +0.4%
Ожидание         1 ч 09 мин      1 ч 09 мин      -0.2%
```

Расхождение больше допуска — отчёт с указанием ходов, где не совпало; автоматической правки нет.

---

## 13. Алгоритм агента

### 13.1. Конфигурация `devplan.yaml`

```yaml
service_url: https://devplan.example.local
agent_token: "" # заполняется при регистрации, хранится в защищённом хранилище
timezone: Europe/Moscow
claude_projects_dir: C:\Users\<user>\.claude\projects
opencode_db: C:\Users\<user>\.local\share\opencode\opencode.db
repositories:
  - path: D:\Projects\Accounting
    project_key: accounting
    repository_url: https://git.rscloud.ru/rbcode/rbcode-accounting.git
spool:
  max_mb: 100
  max_days: 30
privacy:
  send_commit_subject: true
  send_commit_author: true
  send_tool_names: false
```

`repository_url` в локальном конфиге должен совпадать с серверным (нормализация: без `.git`, без завершающего `/`, lower-case host).

### 13.2. Команды

| Команда | Назначение |
|---|---|
| `devplan enroll --code <code> --service <url>` | Регистрация, сохранение токена |
| `devplan run` | Основной цикл сбора и отправки |
| `devplan pause` / `resume` | Пауза/возобновление |
| `devplan doctor` | Проверка конфигурации, доступа, журналов, часов, связи |
| `devplan reconcile --branch ... --from ... --to ...` | Сверка с сервером |
| `devplan export-outbox` | Диагностическая выгрузка очереди (без содержимого) |
| `devplan version` | Версия и проверка обновления |

### 13.3. Основной цикл

1. Загрузить конфигурацию; проверить токен; получить `/config`.
2. Найти журналы Claude Code в `claude_projects_dir` и базу OpenCode в `opencode_db`.
3. Прочитать новые строки журналов и сессии/сообщения OpenCode.
4. Отфильтровать записи по каталогу (`cwd`/`worktree`), соответствующему репозиториям.
5. Построить ходы и посчитать метрики.
6. Сформировать снимки сессий; отправить новые/изменённые.
7. Просканировать git на новые коммиты; отправить.
8. Отправить heartbeat.
9. Повторить через `snapshot_interval_seconds` или при новом ходе.

### 13.4. Частота

| Событие | Частота |
|---|---|
| Heartbeat | 60 с (active), 5 мин (idle) |
| Снимок сессии | при завершении хода, каждые 5 мин активной работы, при завершении сессии |
| Коммиты | каждые 60 с |
| Конфигурация | при старте и раз в час |
| Сверка | раз в сутки |

### 13.5. Диагностика

`devplan doctor` проверяет:

- доступ к `claude_projects_dir`;
- наличие журналов и свежесть;
- права на чтение git-репозиториев;
- соединение с сервером и TLS;
- валидность токена;
- расхождение часов;
- размер очереди;
- версию агента.

Вывод — человеческим языком, без путей и содержимого в отправляемых данных.

---

## 14. Версионирование

- Версия API — в пути (`/ingest/v1`).
- `schema_version` — в батче и конфигурации.
- Добавление полей — без смены версии; агент игнорирует неизвестные поля.
- Удаление/переименование полей — новая версия `/ingest/v2`; v1 поддерживается 12 месяцев.
- Сервер хранит `agent_version` в сессиях и батчах; при ошибках видно, какая версия прислала данные.
- `min_agent_version` — принудительное обновление; агент показывает сообщение и продолжает работу, если сервер не блокирует.

---

## 15. Коды ошибок

| Код | HTTP | Значение | Что делать агенту |
|---|---|---|---|
| `UNAUTHORIZED` | 401 | Токен недействителен | Остановить отправку, требовать регистрацию |
| `FORBIDDEN` | 403 | Нет scope | Остановить, сообщить администратору |
| `VALIDATION` | 422 | Ошибка полей события | Не повторять, записать `agent.error` |
| `SCHEMA_UNSUPPORTED` | 422 | Версия схемы не поддерживается | Обновить агент |
| `PAYLOAD_TOO_LARGE` | 413 | Батч больше лимита | Разбить на части |
| `RATE_LIMITED` | 429 | Слишком часто | Ждать `Retry-After` |
| `CONFLICT` | 409 | Конфликт ревизии/кода | Не повторять, записать |
| `ENROLLMENT_EXPIRED` | 410 | Код регистрации истёк | Получить новый код |
| `INTERNAL` | 500 | Ошибка сервера | Повторить с задержкой |
| `UNAVAILABLE` | 503 | Сервис недоступен | Повторить с задержкой |

Тело ошибки:

```json
{
  "type": "https://devplan.example.local/errors/validation",
  "title": "Ошибка валидации",
  "status": 422,
  "code": "VALIDATION",
  "detail": "Поле payload.turns[0].ended_at раньше started_at",
  "event_id": "01J8Z4A1B2C3D4E5F6G7H8J9K1"
}
```

---

## 16. Полный пример батча

```json
{
  "schema_version": "1.0",
  "batch_id": "01J8Z4A1B2C3D4E5F6G7H8J9K0",
  "agent_id": "agt_01J8Z3K4M5N6P7Q8R9S0T1U2V3",
  "sent_at": "2026-11-30T12:00:05Z",
  "events": [
    {
      "event_id": "01J8Z4A1B2C3D4E5F6G7H8J9K1",
      "type": "agent.heartbeat",
      "occurred_at": "2026-11-30T12:00:00Z",
      "payload": {
        "agent_version": "0.1.0",
        "status": "active",
        "current_project_key": "accounting",
        "current_branch": "stage/02c-pechatnye-formy",
        "current_session_id": "63c219b2-274b-4ca7-87cb-6135d6389b33",
        "queue_size": 0,
        "last_event_at": "2026-11-30T11:59:58Z",
        "clock_skew_ms": 120
      }
    },
    {
      "event_id": "01J8Z4A1B2C3D4E5F6G7H8J9K2",
      "type": "session.snapshot",
      "occurred_at": "2026-11-30T12:00:01Z",
      "payload": {
        "session_id": "63c219b2-274b-4ca7-87cb-6135d6389b33",
        "external_session_id": "63c219b2-274b-4ca7-87cb-6135d6389b33",
        "project_key": "accounting",
        "repository_url": "https://git.rscloud.ru/rbcode/rbcode-accounting.git",
        "started_at": "2026-11-30T11:45:09Z",
        "ended_at": "2026-11-30T12:00:00Z",
        "timezone": "Europe/Moscow",
        "revision": 2,
        "is_final": false,
        "agent_version": "0.1.0",
        "totals": {
          "turns": 2,
          "active_seconds": 535.0,
          "wait_seconds": 356.0,
          "break_seconds": 0.0,
          "tokens": {
            "input": 120,
            "output": 3400,
            "cache_creation": 8000,
            "cache_read": 24000
          },
          "subagent_tokens": {
            "input": 0,
            "output": 0,
            "cache_creation": 0,
            "cache_read": 0
          }
        },
        "models": [
          {
            "model": "claude-sonnet-4-5",
            "turns": 2,
            "tokens": {
              "input": 120,
              "output": 3400,
              "cache_creation": 8000,
              "cache_read": 24000
            }
          }
        ],
        "turns": [
          {
            "turn_id": "01J8Z4B2C3D4E5F6G7H8J9K0L1",
            "seq": 1,
            "started_at": "2026-11-30T11:45:09Z",
            "ended_at": "2026-11-30T11:52:04Z",
            "branch": "stage/02c-pechatnye-formy",
            "stage_key": "02c",
            "model": "claude-sonnet-4-5",
            "is_subagent": false,
            "active_seconds": 415.0,
            "wait_seconds": 0.0,
            "break_seconds": 0.0,
            "tokens": {
              "input": 60,
              "output": 1700,
              "cache_creation": 4000,
              "cache_read": 12000
            },
            "tool_calls": 6,
            "tool_names": ["Read", "Edit"]
          },
          {
            "turn_id": "01J8Z4B2C3D4E5F6G7H8J9K0L2",
            "seq": 2,
            "started_at": "2026-11-30T11:53:00Z",
            "ended_at": "2026-11-30T12:00:00Z",
            "branch": "stage/02c-pechatnye-formy",
            "stage_key": "02c",
            "model": "claude-sonnet-4-5",
            "is_subagent": false,
            "active_seconds": 120.0,
            "wait_seconds": 300.0,
            "break_seconds": 0.0,
            "tokens": {
              "input": 60,
              "output": 1700,
              "cache_creation": 4000,
              "cache_read": 12000
            },
            "tool_calls": 6,
            "tool_names": ["Read", "Edit"]
          }
        ]
      }
    },
    {
      "event_id": "01J8Z4A1B2C3D4E5F6G7H8J9K3",
      "type": "commit.created",
      "occurred_at": "2026-11-30T12:00:02Z",
      "payload": {
        "sha": "56df80e9a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6",
        "short_sha": "56df80e",
        "project_key": "accounting",
        "repository_url": "https://git.rscloud.ru/rbcode/rbcode-accounting.git",
        "branch": "stage/02c-pechatnye-formy",
        "committed_at": "2026-11-30T11:59:00Z",
        "author_email": "developer@example.com",
        "subject": "02c: итоги стадии",
        "files_changed": 4,
        "insertions": 120,
        "deletions": 8
      }
    }
  ]
}
```

---

## 17. Чек-лист реализации агента

- [ ] Регистрация по одноразовому коду, токен в защищённом хранилище.
- [ ] Чтение `devplan.yaml`, проверка путей и прав.
- [ ] Поиск журналов Claude Code, инкрементальное чтение, контрольные точки.
- [ ] Фильтр по `cwd` и репозиториям.
- [ ] Разбор ходов и токенов по правилам раздела 12.
- [ ] Расчёт активного времени, ожидания, перерыва.
- [ ] Определение ветки и стадии.
- [ ] Снимки сессий с ревизиями.
- [ ] Сбор коммитов.
- [ ] Heartbeat.
- [ ] Очередь SQLite, повторы, ограничения.
- [ ] Фильтр приватности.
- [ ] `doctor` и `reconcile`.
- [ ] Логи без содержимого.
- [ ] Тесты на golden-журналах Accounting.
- [ ] Сверка с `claude-usage.ps1`: сессии, ходы, токены, время.
- [ ] Установка и инструкция для Windows.
