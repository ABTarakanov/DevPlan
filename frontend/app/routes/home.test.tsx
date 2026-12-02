// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type {
  CurrentUserResponse,
  DashboardResponse,
  DashboardStage,
} from "~/api/generated";

import Home from "./home";

const LEAD: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000002",
  UserName: "lead",
  DisplayName: "Тимлид",
  Role: "TechLead",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

const RISK: DashboardStage = {
  StageId: "00000000-0000-0000-0000-000000000020",
  ProjectId: "00000000-0000-0000-0000-000000000010",
  ProjectKey: "accounting",
  ProjectName: "Бухгалтерия",
  StageKey: "03",
  StageTitle: "Планы",
  Health: "AtRisk",
  DueDate: "2026-12-05",
  EtaDate: "2026-12-09",
  ProgressPercent: "50.00",
};

const UPCOMING: DashboardStage = {
  ...RISK,
  StageId: "00000000-0000-0000-0000-000000000021",
  StageKey: "04",
  StageTitle: "Печатные формы",
  Health: "OnTrack",
  DueDate: "2026-12-04",
  EtaDate: "2026-12-03",
  ProgressPercent: "80.00",
};

const DASHBOARD: DashboardResponse = {
  Users: 5,
  Projects: 2,
  Stages: 3,
  AgentsOnline: 1,
  Unmapped: 4,
  StagesAtRisk: 1,
  StagesOverdue: 0,
  StagesNoData: 0,
  OverloadedPeople: 1,
  OpenAlerts: 1,
  RiskStages: [RISK],
  UpcomingCompletions: [UPCOMING],
  RecentAlerts: [
    {
      Id: "00000000-0000-0000-0000-000000000030",
      Type: "AtRisk",
      Severity: "Warning",
      EntityType: "Stage",
      EntityId: RISK.StageId,
      Message: "Стадия «Планы» в риске: ETA позже срока.",
      Status: "Open",
      CreatedAt: "2026-12-02T09:00:00Z",
      UpdatedAt: "2026-12-02T09:00:00Z",
      AcknowledgedAt: null,
      AcknowledgedBy: null,
      AcknowledgedByName: null,
      ResolvedAt: null,
      ResolvedBy: null,
      ResolvedByName: null,
      Link: `/stages/${RISK.StageId}`,
    },
  ],
  GeneratedAt: "2026-12-02T10:00:00Z",
};

function renderScreen(user: CurrentUserResponse) {
  const Stub = createRoutesStub([
    {
      path: "/",
      Component: Home,
      HydrateFallback: () => null,
      loader: () => ({ user, dashboard: DASHBOARD }),
    },
    { path: "/stages/:id", Component: () => null },
    { path: "/plan-fact", Component: () => null },
    { path: "/alerts", Component: () => null },
    { path: "/workload/:userId", Component: () => null },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/"]} />
    </MantineProvider>,
  );
}

describe("экран «Обзор»", () => {
  it("показывает риски, завершения и последние алерты", async () => {
    renderScreen(LEAD);

    expect(
      await screen.findByRole("heading", { name: "Обзор" }),
    ).toBeInTheDocument();
    expect(screen.getByText("В риске")).toBeInTheDocument();
    expect(screen.getAllByText("Завершения на неделе").length).toBeGreaterThan(
      0,
    );
    expect(screen.getAllByText("Планы").length).toBeGreaterThan(0);
    expect(screen.getByText("Печатные формы")).toBeInTheDocument();
    expect(screen.getByText(/в риске: ETA позже срока/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Все алерты" })).toHaveAttribute(
      "href",
      "/alerts",
    );
    expect(screen.getByRole("link", { name: "План / факт" })).toHaveAttribute(
      "href",
      "/plan-fact",
    );
  });

  it("разработчик видит свои данные и не получает ссылок на план / факт и алерты", async () => {
    renderScreen({ ...LEAD, Role: "Developer" });

    expect(
      await screen.findByRole("link", { name: "Мои данные" }),
    ).toHaveAttribute("href", `/workload/${LEAD.Id}`);
    expect(screen.queryByRole("link", { name: "План / факт" })).toBeNull();
    expect(screen.queryByRole("link", { name: "Все алерты" })).toBeNull();
  });
});
