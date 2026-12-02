// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type { CurrentUserResponse, ForecastThresholds } from "~/api/generated";

import SettingsForecast from "./settings-forecast";

const ADMIN: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000001",
  UserName: "admin",
  DisplayName: "Администратор",
  Role: "Admin",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

const SETTINGS: ForecastThresholds = {
  PlanFactWarningPercent: "110",
  PlanFactCriticalPercent: "130",
  AtRiskDays: 7,
  IdleStageDays: 3,
  AgentOfflineHours: 24,
  TokenSpikeMultiplier: "2.5",
  TokenSpikeMinTokens: 1_000_000,
};

describe("экран «Пороги прогноза»", () => {
  it("показывает текущие пороги и объясняет их влияние", async () => {
    const Stub = createRoutesStub([
      {
        path: "/settings/forecast",
        Component: SettingsForecast,
        HydrateFallback: () => null,
        loader: () => ({ user: ADMIN, settings: SETTINGS }),
        action: () => ({ ok: "ok" }),
      },
    ]);
    render(
      <MantineProvider>
        <Stub initialEntries={["/settings/forecast"]} />
      </MantineProvider>,
    );

    expect(
      await screen.findByRole("heading", { name: "Пороги прогноза" }),
    ).toBeInTheDocument();
    expect(screen.getByLabelText(/Порог предупреждения, %/)).toHaveValue(110);
    expect(screen.getByLabelText(/Критичный порог, %/)).toHaveValue(130);
    expect(screen.getByLabelText(/Простой стадии, дней/)).toHaveValue(3);
    expect(
      screen.getByText(/Порог риска влияет на health/),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Сохранить" }),
    ).toBeInTheDocument();
  });
});
