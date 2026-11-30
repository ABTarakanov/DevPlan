// Контракт API: генерация и проверка.
//
//   node scripts/api-contract.mjs generate — frontend/openapi.json из бэка (`dotnet run … -- openapi`),
//                                            затем клиент app/api/generated (`openapi-ts`);
//   node scripts/api-contract.mjs check    — то же во временную папку и сравнение с закоммиченным.
//
// Нужны .NET SDK и установленные пакеты фронта (`npm ci`). База не нужна.

import { spawnSync } from "node:child_process";
import {
  mkdirSync,
  readdirSync,
  readFileSync,
  rmSync,
  statSync,
} from "node:fs";
import { join, relative, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const frontend = resolve(fileURLToPath(new URL("..", import.meta.url)));
const apiProject = resolve(frontend, "../backend/src/DevPlan.Api");
const committedDocument = join(frontend, "openapi.json");
const committedClient = join(frontend, "app/api/generated");

function run(command, args, env = {}) {
  const result = spawnSync(command, args, {
    cwd: frontend,
    stdio: "inherit",
    env: { ...process.env, ...env },
  });
  if (result.error) throw result.error;
  if (result.status !== 0) {
    console.error(
      `Команда завершилась с ошибкой: ${command} ${args.join(" ")}`,
    );
    process.exit(result.status ?? 1);
  }
}

function writeDocument(path) {
  run("dotnet", ["run", "--project", apiProject, "--", "openapi", path]);
}

function generateClient(input, output) {
  const cli = join(frontend, "node_modules/@hey-api/openapi-ts/bin/run.js");
  run(process.execPath, [cli], {
    OPENAPI_TS_INPUT: input,
    OPENAPI_TS_OUTPUT: output,
  });
}

function files(directory) {
  return readdirSync(directory, { recursive: true })
    .map(String)
    .filter((name) => statSync(join(directory, name)).isFile())
    .map((name) => name.replaceAll("\\", "/"))
    .sort();
}

const text = (path) => readFileSync(path, "utf8").replaceAll("\r\n", "\n");

function differences(expectedDirectory, actualDirectory) {
  const expected = files(expectedDirectory);
  const actual = files(actualDirectory);
  const all = [...new Set([...expected, ...actual])].sort();
  return all.filter(
    (name) =>
      !expected.includes(name) ||
      !actual.includes(name) ||
      text(join(expectedDirectory, name)) !== text(join(actualDirectory, name)),
  );
}

const mode = process.argv[2];

if (mode === "generate") {
  writeDocument(committedDocument);
  generateClient(committedDocument, committedClient);
} else if (mode === "check") {
  const temp = join(frontend, ".api-check");
  rmSync(temp, { recursive: true, force: true });
  mkdirSync(temp, { recursive: true });
  try {
    const document = join(temp, "openapi.json");
    const client = join(temp, "generated");
    writeDocument(document);
    generateClient(document, client);

    const stale = [];
    if (text(document) !== text(committedDocument)) {
      stale.push(relative(frontend, committedDocument));
    }
    for (const name of differences(client, committedClient)) {
      stale.push(`app/api/generated/${name}`);
    }

    if (stale.length > 0) {
      console.error(
        "\nКонтракт API устарел — выполните `npm run api:generate` и закоммитьте результат:",
      );
      for (const name of stale) console.error(`  ${name}`);
      process.exit(1);
    }
    console.log(
      "\nКонтракт API актуален: openapi.json и app/api/generated совпадают с бэком.",
    );
  } finally {
    rmSync(temp, { recursive: true, force: true });
  }
} else {
  console.error("Использование: node scripts/api-contract.mjs generate|check");
  process.exit(2);
}
