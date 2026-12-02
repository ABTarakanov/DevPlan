-- Нагрузочный сид: 50 агентов × 30 дней на отдельном проекте loadtest.
-- Скрипт идемпотентен: сначала удаляет только свои данные (loadtest / load01..load50),
-- рабочие проекты и пользователей не трогает. Запускать на стенде, не на рабочей базе.
\set ON_ERROR_STOP on

BEGIN;

-- 1. Уборка прошлого прогона -------------------------------------------------
DELETE FROM commits
WHERE project_key = 'loadtest'
   OR agent_id IN (SELECT id FROM agents WHERE machine_id LIKE 'loadtest-%');

DELETE FROM work_sessions
WHERE project_key = 'loadtest'
   OR agent_id IN (SELECT id FROM agents WHERE machine_id LIKE 'loadtest-%');

DELETE FROM usage_reconciliations
WHERE agent_id IN (SELECT id FROM agents WHERE machine_id LIKE 'loadtest-%');

DELETE FROM daily_metrics
WHERE user_id IN (SELECT id FROM users WHERE user_name ~ '^load[0-9]{2}$')
   OR project_id = (SELECT id FROM projects WHERE key = 'loadtest');

DELETE FROM manual_time_entries
WHERE project_id = (SELECT id FROM projects WHERE key = 'loadtest');

DELETE FROM ingest_events
WHERE agent_id IN (SELECT id FROM agents WHERE machine_id LIKE 'loadtest-%');

DELETE FROM ingest_batches
WHERE agent_id IN (SELECT id FROM agents WHERE machine_id LIKE 'loadtest-%');

DELETE FROM agents WHERE machine_id LIKE 'loadtest-%';
DELETE FROM projects WHERE key = 'loadtest';
DELETE FROM users WHERE user_name ~ '^load[0-9]{2}$';

-- 2. 50 сотрудников и агентов ------------------------------------------------
INSERT INTO users (
    id, display_name, is_blocked, organization_id, time_zone, user_name,
    normalized_user_name, email, normalized_email, email_confirmed,
    password_hash, security_stamp, concurrency_stamp, two_factor_enabled,
    phone_number_confirmed, lockout_enabled, access_failed_count, capacity_minutes_per_day)
SELECT
    md5('load-user-' || i)::uuid,
    'Load User ' || i,
    false,
    (SELECT id FROM organizations ORDER BY id LIMIT 1),
    'Europe/Moscow',
    'load' || lpad(i::text, 2, '0'),
    'LOAD' || lpad(i::text, 2, '0'),
    'load' || lpad(i::text, 2, '0') || '@loadtest.local',
    'LOAD' || lpad(i::text, 2, '0') || '@LOADTEST.LOCAL',
    true,
    (SELECT password_hash FROM users
     WHERE user_name IN ('loadadmin', 'admin')
     ORDER BY user_name = 'loadadmin' DESC LIMIT 1),
    'load-stamp-' || i,
    'load-stamp-' || i,
    false,
    false,
    true,
    0,
    480
FROM generate_series(1, 50) AS i;

INSERT INTO agents (
    id, user_id, machine_id, name, os, version, time_zone, created_at,
    last_seen_at, last_heartbeat_at, last_status, status)
SELECT
    md5('load-agent-' || i)::uuid,
    md5('load-user-' || i)::uuid,
    'loadtest-' || lpad(i::text, 2, '0'),
    'Load Agent ' || lpad(i::text, 2, '0'),
    'Windows',
    '0.6.0',
    'Europe/Moscow',
    now() - interval '30 days',
    now(),
    now(),
    'active',
    'Active'
FROM generate_series(1, 50) AS i;

-- 3. Проект и 20 стадий с утверждённым baseline-планом -----------------------
INSERT INTO projects (
    id, organization_id, key, name, description, status, owner_id,
    start_date, due_date, created_at, updated_at, created_by)
VALUES (
    md5('load-project')::uuid,
    (SELECT id FROM organizations ORDER BY id LIMIT 1),
    'loadtest',
    'Нагрузочный тест',
    'Синтетические данные проверки 50 агентов × 30 дней',
    'Active',
    (SELECT id FROM users
     WHERE user_name IN ('loadadmin', 'admin')
     ORDER BY user_name = 'loadadmin' DESC LIMIT 1),
    current_date - 30,
    current_date + 30,
    now() - interval '30 days',
    now(),
    (SELECT id FROM users
     WHERE user_name IN ('loadadmin', 'admin')
     ORDER BY user_name = 'loadadmin' DESC LIMIT 1));

INSERT INTO stages (
    id, project_id, key, number, title, status, branch, owner_id,
    planned_start, planned_end, actual_start, created_at, updated_at, created_by)
SELECT
    md5('load-stage-' || i)::uuid,
    md5('load-project')::uuid,
    'lt-' || lpad(i::text, 2, '0'),
    i,
    'Нагрузочная стадия ' || i,
    'InProgress',
    'stage/lt-' || lpad(i::text, 2, '0'),
    md5('load-user-' || i)::uuid,
    current_date - 30,
    current_date + 10,
    now() - interval '30 days',
    now() - interval '30 days',
    now(),
    (SELECT id FROM users
     WHERE user_name IN ('loadadmin', 'admin')
     ORDER BY user_name = 'loadadmin' DESC LIMIT 1)
FROM generate_series(1, 20) AS i;

INSERT INTO stage_plans (
    id, stage_id, version, status, due_date, planned_tokens, planned_tokens_basis,
    planned_active_hours, planned_people_hours, planned_calendar_days,
    created_by, created_at, approved_by, approved_at)
SELECT
    md5('load-plan-' || i)::uuid,
    md5('load-stage-' || i)::uuid,
    1,
    'Active',
    current_date + 10,
    8000000,
    'Total',
    40,
    80,
    20,
    (SELECT id FROM users
     WHERE user_name IN ('loadadmin', 'admin')
     ORDER BY user_name = 'loadadmin' DESC LIMIT 1),
    now() - interval '29 days',
    (SELECT id FROM users
     WHERE user_name IN ('loadadmin', 'admin')
     ORDER BY user_name = 'loadadmin' DESC LIMIT 1),
    now() - interval '29 days'
FROM generate_series(1, 20) AS i;

INSERT INTO stage_steps (
    id, plan_id, seq, title, estimate_tokens, estimate_hours, status)
SELECT
    md5('load-step-' || i || '-' || s)::uuid,
    md5('load-plan-' || i)::uuid,
    s,
    'Шаг ' || s,
    2000000,
    10,
    'Planned'
FROM generate_series(1, 20) AS i
CROSS JOIN generate_series(1, 3) AS s;

UPDATE stages
SET current_plan_id = md5('load-plan-' || number)::uuid
WHERE project_id = md5('load-project')::uuid;

-- 4. 50 агентов × 30 дней × 1 сессия × 20 ходов ------------------------------
INSERT INTO work_sessions (
    id, agent_id, user_id, external_session_id, project_key, repository_url,
    started_at, ended_at, time_zone, agent_version, models_json, is_final,
    revision, turn_count, active_seconds, wait_seconds, break_seconds,
    tokens_input, tokens_output, tokens_cache_creation, tokens_cache_read,
    subagent_tokens_input, subagent_tokens_output,
    subagent_tokens_cache_creation, subagent_tokens_cache_read,
    payload_hash, created_at, updated_at, project_id, repository_key)
SELECT
    md5('load-session-' || a || '-' || d)::uuid,
    md5('load-agent-' || a)::uuid,
    md5('load-user-' || a)::uuid,
    'load-session-' || a || '-' || d,
    'loadtest',
    'https://example.invalid/loadtest.git',
    current_date - (29 - d) * interval '1 day' + (8 + (a % 8)) * interval '1 hour',
    current_date - (29 - d) * interval '1 day' + (10 + (a % 8)) * interval '1 hour',
    'Europe/Moscow',
    '0.6.0',
    '["claude-sonnet-4-5"]',
    true,
    1,
    20,
    4800,
    1200,
    0,
    60000,
    16000,
    40000,
    240000,
    0, 0, 0, 0,
    md5('load-session-' || a || '-' || d),
    now(),
    now(),
    md5('load-project')::uuid,
    'loadtest'
FROM generate_series(1, 50) AS a
CROSS JOIN generate_series(0, 29) AS d;

INSERT INTO work_turns (
    id, session_id, turn_id, seq, started_at, ended_at, branch, stage_key,
    model, is_subagent, active_seconds, wait_seconds, break_seconds,
    tokens_input, tokens_output, tokens_cache_creation, tokens_cache_read,
    tool_calls, tool_names_json, break_before_seconds, wait_before_seconds,
    project_id, stage_id)
SELECT
    md5('load-turn-' || a || '-' || d || '-' || t)::uuid,
    md5('load-session-' || a || '-' || d)::uuid,
    'load-turn-' || a || '-' || d || '-' || t,
    t,
    current_date - (29 - d) * interval '1 day'
        + (8 + (a % 8)) * interval '1 hour' + (t * 5) * interval '1 minute',
    current_date - (29 - d) * interval '1 day'
        + (8 + (a % 8)) * interval '1 hour' + (t * 5 + 2) * interval '1 minute',
    'stage/lt-' || lpad((1 + ((a + d + t) % 20))::text, 2, '0'),
    'lt-' || lpad((1 + ((a + d + t) % 20))::text, 2, '0'),
    CASE WHEN t % 4 = 0 THEN 'claude-haiku-4-5' ELSE 'claude-sonnet-4-5' END,
    false,
    180 + (t % 3) * 60,
    30,
    0,
    2500 + ((a * 13 + d * 7 + t * 3) % 1500),
    600 + ((a * 7 + d * 3 + t * 5) % 400),
    1000 + ((a * 5 + d * 11 + t * 7) % 800),
    8000 + ((a * 3 + d * 17 + t * 11) % 3000),
    2,
    null,
    0,
    0,
    md5('load-project')::uuid,
    md5('load-stage-' || (1 + ((a + d + t) % 20)))::uuid
FROM generate_series(1, 50) AS a
CROSS JOIN generate_series(0, 29) AS d
CROSS JOIN generate_series(1, 20) AS t;

-- 5. По одному коммиту на агента в день --------------------------------------
INSERT INTO commits (
    id, agent_id, user_id, project_key, repository_url, sha, branch,
    committed_at, author_email, subject, files_changed, insertions, deletions,
    received_at, project_id, repository_key, stage_id)
SELECT
    md5('load-commit-' || a || '-' || d)::uuid,
    md5('load-agent-' || a)::uuid,
    md5('load-user-' || a)::uuid,
    'loadtest',
    'https://example.invalid/loadtest.git',
    md5('load-commit-' || a || '-' || d),
    'stage/lt-' || lpad((1 + ((a + d) % 20))::text, 2, '0'),
    current_date - (29 - d) * interval '1 day' + (9 + (a % 8)) * interval '1 hour',
    'load' || lpad(a::text, 2, '0') || '@loadtest.local',
    'Load test: stage ' || (1 + ((a + d) % 20)),
    2 + ((a + d) % 8),
    20 + ((a * 3 + d) % 100),
    5 + ((a + d * 2) % 30),
    now(),
    md5('load-project')::uuid,
    'loadtest',
    md5('load-stage-' || (1 + ((a + d) % 20)))::uuid
FROM generate_series(1, 50) AS a
CROSS JOIN generate_series(0, 29) AS d;

COMMIT;

-- 6. Итог для протокола ------------------------------------------------------
SELECT
    (SELECT count(*) FROM agents WHERE machine_id LIKE 'loadtest-%') AS agents,
    (SELECT count(*) FROM work_sessions WHERE project_key = 'loadtest') AS sessions,
    (SELECT count(*) FROM work_turns wt
       JOIN work_sessions ws ON ws.id = wt.session_id
      WHERE ws.project_key = 'loadtest') AS turns,
    (SELECT count(*) FROM commits WHERE project_key = 'loadtest') AS commits,
    (SELECT count(*) FROM stages WHERE project_id = md5('load-project')::uuid) AS stages;
