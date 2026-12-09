-- Удаление синтетических данных нагрузочного стенда.
-- Маркеры: проект loadtest, пользователи load01..load50 и loadadmin,
-- агенты с machine_id loadtest-* и агенты этих пользователей.
-- Скрипт идемпотентен: на чистом стенде удаляет 0 строк.
\set ON_ERROR_STOP on

BEGIN;

DELETE FROM work_sessions
WHERE user_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$')
   OR agent_id IN (
       SELECT id FROM agents
       WHERE machine_id LIKE 'loadtest-%'
          OR user_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$'));

DELETE FROM commits
WHERE user_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$')
   OR agent_id IN (
       SELECT id FROM agents
       WHERE machine_id LIKE 'loadtest-%'
          OR user_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$'))
   OR project_id IN (SELECT id FROM projects WHERE key = 'loadtest');

DELETE FROM usage_reconciliations
WHERE agent_id IN (
    SELECT id FROM agents
    WHERE machine_id LIKE 'loadtest-%'
       OR user_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$'));

DELETE FROM daily_metrics
WHERE user_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$')
   OR project_id IN (SELECT id FROM projects WHERE key = 'loadtest')
   OR stage_id IN (
       SELECT id FROM stages WHERE project_id IN (SELECT id FROM projects WHERE key = 'loadtest'));

DELETE FROM manual_time_entries
WHERE user_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$')
   OR project_id IN (SELECT id FROM projects WHERE key = 'loadtest');

DELETE FROM absences
WHERE user_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$');

DELETE FROM ingest_events
WHERE agent_id IN (
    SELECT id FROM agents
    WHERE machine_id LIKE 'loadtest-%'
       OR user_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$'));

DELETE FROM ingest_batches
WHERE agent_id IN (
    SELECT id FROM agents
    WHERE machine_id LIKE 'loadtest-%'
       OR user_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$'));

DELETE FROM alerts
WHERE entity_id IN (SELECT id FROM projects WHERE key = 'loadtest')
   OR entity_id IN (
       SELECT id FROM stages WHERE project_id IN (SELECT id FROM projects WHERE key = 'loadtest'));

DELETE FROM audit_log
WHERE actor_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$')
   OR entity_id IN (SELECT id::text FROM projects WHERE key = 'loadtest')
   OR entity_id IN (
       SELECT id::text FROM stages WHERE project_id IN (SELECT id FROM projects WHERE key = 'loadtest'));

DELETE FROM stage_branch_mappings
WHERE project_id IN (SELECT id FROM projects WHERE key = 'loadtest')
   OR stage_id IN (
       SELECT id FROM stages WHERE project_id IN (SELECT id FROM projects WHERE key = 'loadtest'));

DELETE FROM projects WHERE key = 'loadtest';

DELETE FROM agents
WHERE machine_id LIKE 'loadtest-%'
   OR user_id IN (SELECT id FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$');

DELETE FROM users WHERE user_name ~ '^load([0-9]{2}|admin)$';

COMMIT;
