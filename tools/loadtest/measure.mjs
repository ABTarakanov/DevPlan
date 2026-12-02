// Нагрузочный замер dashboard и plan-fact. Без внешних зависимостей: Node 20+.
//
//   node tools/loadtest/measure.mjs --base http://localhost:5081 \
//        --user loadadmin --password LoadTest-2026! --out results.json
//
// Сценарии из ТЗ 10.3:
//   1. 100 последовательных запросов — p95 ≤ 300 мс;
//   2. 50 одновременных пользователей — dashboard p95 ≤ 1,5 с, plan-fact p95 ≤ 2 с;
//   3. 50 запросов/с в течение минуты — без ошибок и деградации.
import { writeFileSync } from 'node:fs';

const args = Object.fromEntries(
  process.argv.slice(2).reduce((acc, item, index, all) => {
    if (item.startsWith('--')) acc.push([item.slice(2), all[index + 1] ?? '']);
    return acc;
  }, []),
);

const base = (args.base ?? 'http://localhost:5081').replace(/\/$/, '');
const user = args.user ?? 'loadadmin';
const password = args.password ?? 'LoadTest-2026!';
const out = args.out ?? 'loadtest-results.json';
const endpoints = {
  dashboard: '/api/v1/dashboard',
  'plan-fact': '/api/v1/plan-fact',
};

function percentile(sorted, p) {
  if (sorted.length === 0) return 0;
  const index = Math.min(sorted.length - 1, Math.ceil((p / 100) * sorted.length) - 1);
  return sorted[Math.max(0, index)];
}

function summarize(values) {
  const sorted = [...values].sort((a, b) => a - b);
  const sum = sorted.reduce((acc, value) => acc + value, 0);
  return {
    count: sorted.length,
    errors: values.filter((value) => value < 0).length,
    avgMs: Number((sum / Math.max(1, sorted.length)).toFixed(1)),
    p50Ms: Number(percentile(sorted.filter((v) => v >= 0), 50).toFixed(1)),
    p95Ms: Number(percentile(sorted.filter((v) => v >= 0), 95).toFixed(1)),
    p99Ms: Number(percentile(sorted.filter((v) => v >= 0), 99).toFixed(1)),
    maxMs: Number(Math.max(0, ...sorted).toFixed(1)),
  };
}

async function login() {
  const response = await fetch(`${base}/api/v1/auth/login`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ userName: user, password }),
  });
  if (!response.ok) throw new Error(`login ${response.status}: ${await response.text()}`);
  const cookies = response.headers.getSetCookie?.() ?? [];
  const cookie = cookies
    .map((item) => item.split(';')[0])
    .filter((item) => !item.endsWith('='))
    .join('; ');
  if (!cookie) throw new Error('login не вернул cookie сессии');
  return cookie;
}

async function hit(cookie, path) {
  const started = performance.now();
  try {
    const response = await fetch(`${base}${path}`, { headers: { cookie } });
    await response.arrayBuffer();
    if (!response.ok) return -1;
    return performance.now() - started;
  } catch {
    return -1;
  }
}

async function sequential(cookie, path, count) {
  const values = [];
  for (let i = 0; i < count; i++) values.push(await hit(cookie, path));
  return values;
}

async function concurrent(cookie, path, workers, perWorker) {
  const values = [];
  await Promise.all(
    Array.from({ length: workers }, async () => {
      for (let i = 0; i < perWorker; i++) values.push(await hit(cookie, path));
    }),
  );
  return values;
}

async function fixedRate(cookie, paths, ratePerSecond, seconds) {
  const total = ratePerSecond * seconds;
  const interval = 1000 / ratePerSecond;
  const values = new Map(paths.map((path) => [path, []]));
  const started = performance.now();
  const tasks = [];
  for (let i = 0; i < total; i++) {
    const path = paths[i % paths.length];
    const due = started + i * interval;
    const wait = due - performance.now();
    if (wait > 0) await new Promise((resolve) => setTimeout(resolve, wait));
    tasks.push(hit(cookie, path).then((value) => values.get(path).push(value)));
  }
  await Promise.all(tasks);
  const elapsedSeconds = (performance.now() - started) / 1000;
  return { values, elapsedSeconds };
}

const cookie = await login();
const health = await fetch(`${base}/health`).then((response) => response.text());

const report = {
  startedAt: new Date().toISOString(),
  base,
  health,
  scenarios: {},
};

// 1. Один пользователь: 100 запросов подряд.
for (const [name, path] of Object.entries(endpoints)) {
  await sequential(cookie, path, 10); // прогрев
  report.scenarios[`single:${name}`] = summarize(await sequential(cookie, path, 100));
}

// 2. 50 одновременных пользователей по 20 запросов.
for (const [name, path] of Object.entries(endpoints)) {
  report.scenarios[`concurrent50:${name}`] = summarize(
    await concurrent(cookie, path, 50, 20),
  );
}

// 3. 50 запросов/с в течение 60 секунд, половина на каждый экран.
const fixed = await fixedRate(cookie, Object.values(endpoints), 50, 60);
for (const [name, path] of Object.entries(endpoints)) {
  report.scenarios[`rps50:${name}`] = {
    ...summarize(fixed.values.get(path)),
    elapsedSeconds: Number(fixed.elapsedSeconds.toFixed(1)),
  };
}

report.finishedAt = new Date().toISOString();
writeFileSync(out, JSON.stringify(report, null, 2), 'utf8');

const rows = Object.entries(report.scenarios).map(([name, value]) => ({
  Сценарий: name,
  Запросов: value.count,
  Ошибок: value.errors,
  p50: value.p50Ms,
  p95: value.p95Ms,
  p99: value.p99Ms,
  max: value.maxMs,
}));
console.table(rows);
console.log(`Результат: ${out}`);
