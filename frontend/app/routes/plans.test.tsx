// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type { CurrentUserResponse, StageListItem } from "~/api/generated";

import Plans from "./plans";

const LEAD: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000002",
  UserName: "lead",
  DisplayName: "Тимлид",
  Role: "TechLead",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

const WITH_PLAN: StageListItem = {
  Id: "00000000-0000-0000-0000-000000000020",
  ProjectId: "00000000-0000-0000-0000-000000000010",
  ProjectKey: "accounting",
  ProjectName: "Бухгалтерия",
  Key: "03",
  Title: "Планы",
  Status: "InProgress",
  Branch: "stage/03-plany",
  OwnerId: null,
  OwnerName: "Тимлид",
  PlannedStart: null,
  PlannedEnd: null,
  ActualStart: null,
  ActualEnd: null,
  ArchivedAt: null,
  ArchiveReason: null,
  Turns: 1,
  ActiveSeconds: 60,
  TokensTotal: 1000,
  Commits: 2,
  LastActivityAt: null,
  ActivePlan: {
    Id: "00000000-0000-0000-0000-000000000040",
    Version: 2,
    Status: "Active",
    DueDate: "2026-12-20",
    PlannedTokens: 1_000_000,
    PlannedTokensBasis: "Total",
    PlannedActiveHours: "12.50",
    PlannedPeopleHours: "24.00",
    PlannedCalendarDays: 15,
    IsBaseline: false,
    TotalSteps: 4,
    CompletedSteps: 1,
    ProgressPercent: "25.00",
  },
  LatestPlan: null,
};

const DRAFT_ONLY: StageListItem = {
  ...WITH_PLAN,
  Id: "00000000-0000-0000-0000-000000000021",
  Key: "04",
  Title: "Печатные формы",
  ActivePlan: null,
  LatestPlan: {
    Id: "00000000-0000-0000-0000-000000000041",
    Version: 1,
    Status: "Draft",
    DueDate: null,
    PlannedTokens: null,
    PlannedTokensBasis: "Total",
    PlannedActiveHours: null,
    PlannedPeopleHours: null,
    PlannedCalendarDays: null,
    IsBaseline: false,
    TotalSteps: 0,
    CompletedSteps: 0,
    ProgressPercent: null,
  },
};

const NO_PLAN: StageListItem = {
  ...WITH_PLAN,
  Id: "00000000-0000-0000-0000-000000000022",
  Key: "05",
  Title: "Без плана",
  ActivePlan: null,
  LatestPlan: null,
};

function renderScreen(stages: StageListItem[]) {
  const Stub = createRoutesStub([
    {
      path: "/plans",
      Component: Plans,
      HydrateFallback: () => null,
      loader: () => ({ user: LEAD, stages }),
    },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/plans"]} />
    </MantineProvider>,
  );
}

describe("экран «Планы»", () => {
  it("показывает активный план, черновик и стадию без плана", async () => {
    renderScreen([WITH_PLAN, DRAFT_ONLY, NO_PLAN]);

    expect(
      await screen.findByRole("heading", { name: "Планы" }),
    ).toBeInTheDocument();
    expect(screen.getAllByText("Бухгалтерия").length).toBeGreaterThan(0);
    expect(screen.getByText("v2 · Активен")).toBeInTheDocument();
    expect(screen.getByText("v1 · Черновик")).toBeInTheDocument();
    expect(screen.getAllByText("1 / 4").length).toBeGreaterThan(0);
    expect(screen.getAllByText("25 %").length).toBeGreaterThan(0);
    expect(screen.getByText("не задан")).toBeInTheDocument();
    expect(screen.getByText("Только черновик")).toBeInTheDocument();
  });

  it("без стадий показывает подсказку, а не пустую таблицу", async () => {
    renderScreen([]);

    expect(await screen.findByText(/Стадий пока нет/)).toBeInTheDocument();
  });
});
