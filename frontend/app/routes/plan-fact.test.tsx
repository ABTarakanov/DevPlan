// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type {
  CurrentUserResponse,
  ForecastThresholds,
  PlanFactResponse,
  PlanFactRow,
  ProjectListItem,
} from "~/api/generated";

import PlanFact from "./plan-fact";

const LEAD: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000002",
  UserName: "lead",
  DisplayName: "Тимлид",
  Role: "TechLead",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

const THRESHOLDS: ForecastThresholds = {
  PlanFactWarningPercent: "110",
  PlanFactCriticalPercent: "130",
  AtRiskDays: 7,
  IdleStageDays: 3,
  AgentOfflineHours: 24,
  TokenSpikeMultiplier: "2.5",
  TokenSpikeMinTokens: 1_000_000,
};

const PROJECT: ProjectListItem = {
  Id: "00000000-0000-0000-0000-000000000010",
  Key: "accounting",
  Name: "Бухгалтерия",
  Status: "Active",
  OwnerId: null,
  OwnerName: null,
  ActiveStages: 1,
  TotalStages: 1,
  Participants: 1,
  UnmappedCount: 0,
  LastActivityAt: null,
  CreatedAt: "2026-12-01T09:00:00Z",
};

function row(overrides: Partial<PlanFactRow> = {}): PlanFactRow {
  const stageId = overrides.StageId ?? "00000000-0000-0000-0000-000000000020";
  const title = overrides.StageTitle ?? "Планы";
  return {
    StageId: stageId,
    ProjectId: PROJECT.Id,
    ProjectKey: PROJECT.Key,
    ProjectName: PROJECT.Name,
    StageKey: "03",
    StageNumber: 3,
    StageTitle: title,
    StageStatus: "InProgress",
    OwnerId: null,
    OwnerName: "Тимлид",
    PlannedStart: "2026-12-01",
    PlannedEnd: "2026-12-25",
    ActualStart: "2026-12-01T10:00:00Z",
    ActualEnd: null,
    CreatedAt: "2026-12-01T09:00:00Z",
    Plan: {
      HasPlan: true,
      Version: 1,
      IsBaseline: true,
      DueDate: "2026-12-25",
      PlannedTokens: 1000,
      PlannedTokensBasis: "Total",
      PlannedActiveHours: "12.50",
      PlannedPeopleHours: "24.00",
      PlannedCalendarDays: 15,
      TotalSteps: 2,
      CompletedSteps: 1,
      ProgressPercent: "50.00",
    },
    Actual: {
      TokensTotal: 400,
      TokensInPlanBasis: 400,
      TokensInput: 300,
      TokensOutput: 100,
      TokensCacheCreation: 0,
      TokensCacheRead: 0,
      ActiveSeconds: 7200,
      ActiveHours: "2.00",
      ManualMinutes: 600,
      PeopleHours: "10.00",
      Sessions: 1,
      Turns: 4,
      Commits: 2,
      FirstActivityDate: "2026-12-01",
      LastActivityDate: "2026-12-02",
      LastActivityAt: "2026-12-02T10:00:00Z",
      ActualCalendarDays: 5,
    },
    Variance: {
      Tokens: -600,
      TokensPercent: "40.00",
      ActiveHours: "-10.50",
      ActivePercent: "16.00",
      PeopleHours: "-14.00",
      PeoplePercent: "41.67",
      CalendarDays: null,
      Deviation: "OnTrack",
    },
    Forecast: {
      StageId: stageId,
      StageKey: "03",
      StageTitle: title,
      Status: "InProgress",
      DueDate: "2026-12-25",
      EtaDate: "2026-12-20",
      BeyondHorizon: false,
      Method: "Steps",
      Confidence: "High",
      Health: "OnTrack",
      Explanation:
        "Метод: шаги. За 14 дней закрыто 1; скорость 0,07 шаг/день. Осталось 1.",
      RemainingSteps: 1,
      RemainingTokens: 600,
      Velocity: "0.0714",
      ProgressPercent: "50.00",
      ActiveDays14: 4,
      TokenVariation: "0.25",
    },
    ...overrides,
  };
}

const WITHOUT_PLAN = row({
  StageId: "00000000-0000-0000-0000-000000000021",
  StageKey: "04",
  StageTitle: "Без плана",
  Plan: {
    HasPlan: false,
    Version: null,
    IsBaseline: false,
    DueDate: null,
    PlannedTokens: null,
    PlannedTokensBasis: null,
    PlannedActiveHours: null,
    PlannedPeopleHours: null,
    PlannedCalendarDays: null,
    TotalSteps: 0,
    CompletedSteps: 0,
    ProgressPercent: null,
  },
  Actual: {
    TokensTotal: 100,
    TokensInPlanBasis: 100,
    TokensInput: 80,
    TokensOutput: 20,
    TokensCacheCreation: 0,
    TokensCacheRead: 0,
    ActiveSeconds: 600,
    ActiveHours: "0.17",
    ManualMinutes: 0,
    PeopleHours: "0.00",
    Sessions: 1,
    Turns: 1,
    Commits: 0,
    FirstActivityDate: "2026-12-01",
    LastActivityDate: "2026-12-01",
    LastActivityAt: "2026-12-01T10:00:00Z",
    ActualCalendarDays: 1,
  },
  Variance: {
    Tokens: null,
    TokensPercent: null,
    ActiveHours: null,
    ActivePercent: null,
    PeopleHours: null,
    PeoplePercent: null,
    CalendarDays: null,
    Deviation: "NoPlan",
  },
  Forecast: {
    StageId: "00000000-0000-0000-0000-000000000021",
    StageKey: "04",
    StageTitle: "Без плана",
    Status: "InProgress",
    DueDate: null,
    EtaDate: null,
    BeyondHorizon: false,
    Method: "NoData",
    Confidence: "Low",
    Health: "NoData",
    Explanation: "План не задан: прогноз не строится.",
    RemainingSteps: null,
    RemainingTokens: null,
    Velocity: null,
    ProgressPercent: null,
    ActiveDays14: 1,
    TokenVariation: null,
  },
});

function response(rows: PlanFactRow[]): PlanFactResponse {
  const actualTokens = rows.reduce(
    (sum, item) => sum + item.Actual.TokensInPlanBasis,
    0,
  );
  return {
    GeneratedAt: "2026-12-02T10:00:00Z",
    ProjectId: null,
    IncludeClosed: false,
    Thresholds: THRESHOLDS,
    Rows: rows,
    Summary: {
      TotalStages: rows.length,
      OnTrack: rows.filter((item) => item.Forecast.Health === "OnTrack").length,
      AtRisk: rows.filter((item) => item.Forecast.Health === "AtRisk").length,
      Overdue: rows.filter((item) => item.Forecast.Health === "Overdue").length,
      NoDue: rows.filter((item) => item.Forecast.Health === "NoDue").length,
      NoData: rows.filter((item) => item.Forecast.Health === "NoData").length,
      Done: rows.filter((item) => item.Forecast.Health === "Done").length,
      CriticalDeviations: rows.filter(
        (item) => item.Variance.Deviation === "Critical",
      ).length,
      PlannedTokens: 1000,
      ActualTokens: actualTokens,
      TokensPercent: "50.00",
    },
  };
}

function renderScreen(planFact: PlanFactResponse) {
  const Stub = createRoutesStub([
    {
      path: "/plan-fact",
      Component: PlanFact,
      HydrateFallback: () => null,
      loader: () => ({
        user: LEAD,
        planFact,
        projects: [PROJECT],
        projectId: "",
        includeClosed: false,
      }),
    },
    { path: "/stages/:id", Component: () => null },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/plan-fact"]} />
    </MantineProvider>,
  );
}

describe("экран «План / факт»", () => {
  it("показывает сводку, отклонения, ETA, уверенность и health", async () => {
    renderScreen(response([row(), WITHOUT_PLAN]));

    expect(
      await screen.findByRole("heading", { name: "План / факт" }),
    ).toBeInTheDocument();
    expect(screen.getByText(/пороги: риск от/)).toBeInTheDocument();
    expect(screen.getByText("Критичных отклонений")).toBeInTheDocument();
    expect(screen.getAllByText("В графике").length).toBeGreaterThan(0);
    expect(screen.getByText("20.12.2026")).toBeInTheDocument();
    expect(screen.getByText("Высокая")).toBeInTheDocument();
    expect(screen.getByText("метод: Шаги")).toBeInTheDocument();
    expect(screen.getByText("В норме")).toBeInTheDocument();
    expect(screen.getByText(/Метод: шаги/)).toBeInTheDocument();
    expect(screen.getAllByText(/план не задан/i).length).toBeGreaterThan(0);
    expect(
      screen.getByText(/План не задан: прогноз не строится/),
    ).toBeInTheDocument();
  });

  it("без стадий показывает подсказку, а не пустую таблицу", async () => {
    renderScreen(response([]));

    expect(await screen.findByText(/Стадий пока нет/)).toBeInTheDocument();
  });
});
