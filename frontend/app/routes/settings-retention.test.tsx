// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type { RetentionSettings } from "~/api/generated";

import SettingsRetention from "./settings-retention";

const SETTINGS: RetentionSettings = {
  TurnsDays: 90,
  SessionsMonths: 24,
  CommitsMonths: 24,
  DailyMetricsMonths: 36,
  ForecastMonths: 24,
  AuditMonths: 24,
  IngestDays: 30,
  AlertsMonths: 12,
};

function renderScreen() {
  const Stub = createRoutesStub([
    {
      path: "/settings/retention",
      Component: SettingsRetention,
      HydrateFallback: () => null,
      loader: () => ({ settings: SETTINGS }),
    },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/settings/retention"]} />
    </MantineProvider>,
  );
}

describe("экран «Хранение данных»", () => {
  it("показывает сроки и запуск очистки", async () => {
    renderScreen();

    expect(
      await screen.findByRole("heading", { name: "Хранение данных" }),
    ).toBeInTheDocument();
    expect(screen.getByLabelText(/Сырые ходы, дней/)).toHaveValue(90);
    expect(screen.getByLabelText(/Сессии, месяцев/)).toHaveValue(24);
    expect(
      screen.getByRole("button", { name: "Запустить очистку" }),
    ).toBeInTheDocument();
  });
});
