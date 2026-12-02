import { defineConfig } from "vitest/config";

// Отдельно от vite.config.ts: плагин React Router в тестах не нужен.
export default defineConfig({
  resolve: {
    tsconfigPaths: true,
  },
  test: {
    include: ["app/**/*.test.{ts,tsx}"],
    environment: "node",
    setupFiles: ["./vitest.setup.ts"],
    restoreMocks: true,
    unstubEnvs: true,
    // Больше, чем asyncUtilTimeout (5 с): иначе отсутствующий элемент
    // маскируется таймаутом теста вместо понятной ошибки поиска.
    testTimeout: 15000,
  },
});
