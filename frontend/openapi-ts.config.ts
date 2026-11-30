import { defineConfig } from "@hey-api/openapi-ts";

// Клиент API генерируется из контракта бэка (frontend/openapi.json), вручную не пишется.
// OPENAPI_TS_INPUT / OPENAPI_TS_OUTPUT — другой документ и папка вывода для `npm run api:check`.

const API_PREFIX = "/api/v1";
const API_PREFIX_METHOD_NAME = API_PREFIX.split("/")
  .filter(Boolean)
  .map((segment) => `${segment[0].toUpperCase()}${segment.slice(1)}`)
  .join("");

export default defineConfig({
  input: process.env.OPENAPI_TS_INPUT ?? "./openapi.json",
  output: {
    path: process.env.OPENAPI_TS_OUTPUT ?? "./app/api/generated",
    clean: true,
    tsConfigPath: "./tsconfig.json",
    postProcess: ["prettier"],
  },
  plugins: [
    "@hey-api/client-fetch",
    {
      name: "@hey-api/typescript",
      enums: false,
      comments: true,
    },
    {
      name: "@hey-api/sdk",
      paramsStructure: "grouped",
      operations: {
        strategy: "flat",
        methodName: (name) => name.replace(API_PREFIX_METHOD_NAME, ""),
      },
    },
  ],
});
