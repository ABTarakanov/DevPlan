# Нагрузочный стенд

Проверка ТЗ 10.3: 50 агентов × 30 дней, p95 dashboard и план / факта, 50 запросов/с.

## Что внутри

- `seed.sql` — идемпотентный сид: 50 сотрудников `load01…load50`, 50 агентов, 1500 сессий,
  30 000 ходов, 1500 коммитов, 20 стадий с планами. Все данные привязаны к отдельному
  проекту `loadtest`; рабочие проекты не затрагиваются.
- `measure.mjs` — замер без зависимостей (Node 20+): 100 последовательных запросов,
  50 одновременных пользователей по 20 запросов и 50 запросов/с в течение 60 с.

## Подготовка

Сид берёт владельца проекта и хеш пароля из `loadadmin`, а если его нет — из `admin`.
Замеру нужен администратор стенда: в примере `loadadmin` / `LoadTest-2026!`, но подойдёт
любой администратор — передайте его в `--user` и `--password`. Синтетические пользователи
`load01…load50` нужны только для данных и в замер не входят.

```powershell
# сид в контейнерной базе devplan
Get-Content tools/loadtest/seed.sql | docker exec -i devplan-postgres-1 psql -U devplan -d devplan
```

Скрипт можно запускать повторно: он сначала удаляет только свои данные.

## Замер

Локально:

```powershell
node tools/loadtest/measure.mjs --base http://localhost:5081 --out loadtest-results.json
```

В контейнере (как на приёмочном стенде, без накладных расходов на хост-сеть):

```powershell
docker cp tools/loadtest/measure.mjs devplan-web-1:/tmp/measure.mjs
docker exec devplan-web-1 node /tmp/measure.mjs --base http://api:8080 --out /tmp/results.json
docker cp devplan-web-1:/tmp/results.json loadtest-results.json
```

Перед замером API должен быть прогрет, а `docker stats` не должен показывать конкурирующую
нагрузку (например, сборку или другой пилот).

## Результат приёмки 02.12.2026

| Сценарий | p95 | Ошибки |
|---|---:|---:|
| 100 запросов, dashboard | 52,0 мс | 0 |
| 100 запросов, plan-fact | 39,3 мс | 0 |
| 50 одновременно, dashboard | 816,2 мс | 0 |
| 50 одновременно, plan-fact | 649,1 мс | 0 |
| 50 запросов/с, dashboard | 33,7 мс | 0 |
| 50 запросов/с, plan-fact | 99,9 мс | 0 |

Критерии: 100 запросов — p95 ≤ 300 мс; 50 одновременно — dashboard ≤ 1,5 с, plan-fact ≤ 2 с;
50 запросов/с — без ошибок. Все выполнены.

## Убрать синтетику

```sql
DELETE FROM commits WHERE project_key = 'loadtest';
DELETE FROM work_sessions WHERE project_key = 'loadtest';
DELETE FROM daily_metrics
WHERE user_id IN (SELECT id FROM users WHERE user_name ~ '^load[0-9]{2}$')
   OR project_id = (SELECT id FROM projects WHERE key = 'loadtest');
DELETE FROM manual_time_entries WHERE project_id = (SELECT id FROM projects WHERE key = 'loadtest');
DELETE FROM ingest_events WHERE agent_id IN (SELECT id FROM agents WHERE machine_id LIKE 'loadtest-%');
DELETE FROM ingest_batches WHERE agent_id IN (SELECT id FROM agents WHERE machine_id LIKE 'loadtest-%');
DELETE FROM agents WHERE machine_id LIKE 'loadtest-%';
DELETE FROM projects WHERE key = 'loadtest';
DELETE FROM users WHERE user_name ~ '^load[0-9]{2}$';
```

`work_turns` и веточные токены удаляются каскадом вместе с сессиями. Для чистого стенда
проще пересоздать базу.
