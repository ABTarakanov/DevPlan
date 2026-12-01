# DevPlan Agent

Агент читает журналы Claude Code, базу OpenCode и git, считает метаданные и отправляет их в DevPlan.
Промпты, код, diff, содержимое файлов и переменные окружения не читаются и не отправляются.

## Источники сессий

- **Claude Code** — файлы `*.jsonl` в `claude_projects_dir` (по умолчанию
  `%USERPROFILE%\.claude\projects`).
- **OpenCode** — SQLite-база `opencode_db` (по умолчанию
  `%USERPROFILE%\.local\share\opencode\opencode.db`).

Оба источника включены, если путь существует. Сессии OpenCode сопоставляются с репозиториями по каталогу
проекта, ветка определяется по `git reflog` на момент сообщения, поэтому старые сессии попадают в свои стадии.
Субагенты OpenCode учитываются как субагентские токены, отдельными сессиями не становятся.

## Требования

- Windows 10/11 (в MVP токен хранится через DPAPI CurrentUser);
- .NET 10 SDK для сборки или опубликованный `DevPlan.Agent`;
- доступ к серверу DevPlan по HTTPS/HTTP.

## Установка и первый запуск

1. В DevPlan откройте «Агенты» → «Получить код» (администратор может выбрать пользователя).
2. Скопируйте `agent/devplan.example.yaml` в `devplan.yaml` рядом с агентом и заполните пути/репозитории.
3. Соберите или опубликуйте агент:

```powershell
dotnet publish agent/src/DevPlan.Agent -c Release -r win-x64 --self-contained false -o dist/devplan-agent
```

4. Зарегистрируйте устройство:

```powershell
dotnet run --project agent/src/DevPlan.Agent -- enroll --config devplan.yaml --code "dp_enroll_..."
```

Токен сохраняется в `.devplan/agent.token` в защищённом хранилище; в YAML и логи он не пишется.

5. Запустите сбор:

```powershell
dotnet run --project agent/src/DevPlan.Agent -- run --config devplan.yaml
# один цикл для проверки:
dotnet run --project agent/src/DevPlan.Agent -- run --config devplan.yaml --once
```

Агент работает в фоне, не принимает входящие соединения и переживает недоступность сервера: батчи остаются в
SQLite-очереди `.devplan/spool.db` и досылаются позже.

## Команды

| Команда | Назначение |
|---|---|
| `enroll --code <код>` | регистрация, сохранение токена |
| `run [--once]` | сбор, отправка и ожидание следующего цикла |
| `pause` / `resume` | пауза/возобновление |
| `doctor` | проверка конфига, токена, журналов, git, сервера, часов и очереди |
| `reconcile --branch <ветка> --from <дата> --to <дата>` | сверка локальных и серверных итогов |
| `export-outbox` | только число батчей в очереди (без содержимого) |
| `version` | версия агента |

## Сверка с `claude-usage.ps1`

Правила совпадают с Accounting: человеческий промпт открывает ход, паузы ≤ 5 мин — активное время, до 30 мин —
ожидание, больше — перерыв; токены дедуплицируются по `message.id|requestId`, субагенты учитываются отдельно.
Проверка на ветке `stage/00a-karkas` даёт 4 сессии, 28 ходов, 116 008 570 токенов, 2 ч 33 мин активного
времени, 1 ч 37 мин ожидания и 10 ч 30 мин перерывов — как у скрипта.

## Приватность и диагностика

- Локальные логи — `.devplan/agent.log`, без промптов, кода и токенов; ротация по размеру.
- `doctor` не печатает токен.
- `privacy.send_commit_subject` и `send_commit_author` управляют subject/email коммитов; имена инструментов —
  отдельным флагом.
- Отозванный токен даёт 401; выполните `enroll` с новым кодом.
