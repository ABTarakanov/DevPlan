# Резервное копирование

Ежедневный `pg_dump -Fc` базы DevPlan из контейнера PostgreSQL и хранение 30 дней.
RPO ≤ 24 ч обеспечивается расписанием (Task Scheduler / cron), RTO проверен восстановлением
в отдельную базу — секунды на текущем объёме.

## Бэкап

```powershell
# из корня репозитория; по умолчанию пишет в .\backups и хранит 30 дней
.\tools\backup\backup.ps1

# другой контейнер, каталог и срок хранения
.\tools\backup\backup.ps1 -Container devplan-postgres-1 -Database devplan -OutDir D:\Backups\DevPlan -KeepDays 30
```

Пример ежедневного задания (PowerShell от администратора):

```powershell
$action = New-ScheduledTaskAction -Execute "powershell.exe" `
  -Argument "-NoProfile -ExecutionPolicy Bypass -File D:\Projects\DevPlan-stage-06\tools\backup\backup.ps1 -OutDir D:\Backups\DevPlan"
$trigger = New-ScheduledTaskTrigger -Daily -At 02:00
Register-ScheduledTask -TaskName "DevPlan backup" -Action $action -Trigger $trigger -RunLevel Highest
```

## Восстановление

```powershell
# 1. остановить API, чтобы никто не писал в базу
docker stop devplan-api-1

# 2. восстановить дамп в новую базу и переключить приложение
docker exec devplan-postgres-1 createdb -U devplan -O devplan devplan_restore
docker cp .\backups\devplan-20261202T192000Z.dump devplan-postgres-1:/tmp/restore.dump
docker exec devplan-postgres-1 pg_restore -U devplan -d devplan_restore --no-owner --no-privileges /tmp/restore.dump

# 3. проверить счётчики и переименовать базы
docker exec devplan-postgres-1 psql -U devplan -d devplan_restore -c "select count(*) from work_turns;"
```

Для переключения проще указать API строку подключения на `devplan_restore` и перезапустить
контейнер; либо переименовать базы в окне обслуживания. После проверки временную базу можно
удалить: `docker exec devplan-postgres-1 dropdb -U devplan devplan_restore`.

## Проверка 02.12.2026

| Шаг | Результат |
|---|---|
| Дамп `devplan` | 1,9 МБ, 2,2 с |
| Восстановление в `devplan_restore` | 4,2 с |
| Сверка 12 таблиц | счётчики совпали |
| RTO | 4,2 с ≪ 4 ч |
| RPO | ≤ 24 ч (ежедневный запуск) |
