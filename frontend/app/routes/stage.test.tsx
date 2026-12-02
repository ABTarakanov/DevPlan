// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type {
  CurrentUserResponse,
  DeveloperListItem,
  PlanFactRow,
  StageDetail,
} from "~/api/generated";

import Stage from "./stage";

const LEAD: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000002",
  UserName: "lead",
  DisplayName: "Тимлид",
  Role: "TechLead",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

const DEVELOPER: DeveloperListItem = {
  Id: LEAD.Id,
  UserName: "lead",
  DisplayName: "Тимлид",
  Role: "TechLead",
  IsBlocked: false,
};

const STAGE: StageDetail = {
  Id: "00000000-0000-0000-0000-000000000020",
  ProjectId: "00000000-0000-0000-0000-000000000010",
  ProjectKey: "accounting",
  ProjectName: "Бухгалтерия",
  Key: "02c",
  Number: 2,
  Title: "Печатные формы",
  Status: "InProgress",
  Branch: "stage/02c-pechatnye-formy",
  OwnerId: LEAD.Id,
  OwnerName: "Тимлид",
  PlannedStart: "2026-12-01",
  PlannedEnd: "2026-12-10",
  ActualStart: "2026-12-01T10:00:00Z",
  ActualEnd: null,
  CreatedAt: "2026-12-01T09:00:00Z",
  UpdatedAt: "2026-12-01T10:30:00Z",
  ArchivedAt: null,
  ArchiveReason: null,
  Facts: {
    Sessions: 2,
    Turns: 9,
    ActiveSeconds: 5280,
    WaitSeconds: 600,
    BreakSeconds: 0,
    TokensInput: 10,
    TokensOutput: 100,
    TokensCacheCreation: 20,
    TokensCacheRead: 30,
    TokensTotal: 160,
    Commits: 3,
    LastActivityAt: "2026-12-01T10:20:00Z",
  },
  Models: [],
  Participants: [{ UserId: LEAD.Id, UserName: "lead", DisplayName: "Тимлид" }],
  ActivePlan: null,
  LatestPlan: null,
  CanUpdateSteps: true,
  Commits: [],
  History: [
    {
      Id: "00000000-0000-0000-0000-000000000030",
      FromStatus: null,
      ToStatus: "InProgress",
      ChangedBy: LEAD.Id,
      ChangedByName: "Тимлид",
      ChangedAt: "2026-12-01T10:00:00Z",
      Reason: "Создана автоматически по ветке stage/02c-pechatnye-formy",
    },
  ],
  ForecastHistory: [],
};

const PLAN_FACT: PlanFactRow = {
  StageId: STAGE.Id,
  ProjectId: STAGE.ProjectId,
  ProjectKey: STAGE.ProjectKey,
  ProjectName: STAGE.ProjectName,
  StageKey: STAGE.Key,
  StageNumber: STAGE.Number,
  StageTitle: STAGE.Title,
  StageStatus: STAGE.Status,
  OwnerId: STAGE.OwnerId,
  OwnerName: STAGE.OwnerName,
  PlannedStart: STAGE.PlannedStart,
  PlannedEnd: STAGE.PlannedEnd,
  ActualStart: STAGE.ActualStart,
  ActualEnd: STAGE.ActualEnd,
  CreatedAt: STAGE.CreatedAt,
  Plan: {
    HasPlan: true,
    Version: 1,
    IsBaseline: true,
    DueDate: "2026-12-10",
    PlannedTokens: 1000,
    PlannedTokensBasis: "Total",
    PlannedActiveHours: "12.50",
    PlannedPeopleHours: "24.00",
    PlannedCalendarDays: 10,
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
    ActiveSeconds: 5280,
    ActiveHours: "1.47",
    ManualMinutes: 120,
    PeopleHours: "2.00",
    Sessions: 2,
    Turns: 9,
    Commits: 3,
    FirstActivityDate: "2026-12-01",
    LastActivityDate: "2026-12-01",
    LastActivityAt: "2026-12-01T10:20:00Z",
    ActualCalendarDays: 1,
  },
  Variance: {
    Tokens: -600,
    TokensPercent: "40.00",
    ActiveHours: "-11.03",
    ActivePercent: "11.76",
    PeopleHours: "-22.00",
    PeoplePercent: "8.33",
    CalendarDays: null,
    Deviation: "OnTrack",
  },
  Forecast: {
    StageId: STAGE.Id,
    StageKey: STAGE.Key,
    StageTitle: STAGE.Title,
    Status: STAGE.Status,
    DueDate: "2026-12-10",
    EtaDate: "2026-12-08",
    BeyondHorizon: false,
    Method: "Steps",
    Confidence: "Medium",
    Health: "OnTrack",
    Explanation: "Метод: шаги. За 14 дней закрыто 1; осталось 1.",
    RemainingSteps: 1,
    RemainingTokens: 600,
    Velocity: "0.0714",
    ProgressPercent: "50.00",
    ActiveDays14: 5,
    TokenVariation: "0.30",
  },
};

const STAGE_WITH_FACT: StageDetail = {
  ...STAGE,
  PlanFact: PLAN_FACT,
  ForecastHistory: [
    {
      Id: "00000000-0000-0000-0000-000000000040",
      SnapshotDate: "2026-12-02",
      ComputedAt: "2026-12-02T10:00:00Z",
      Method: "Steps",
      EtaDate: "2026-12-08",
      BeyondHorizon: false,
      RemainingSteps: 1,
      RemainingTokens: 600,
      Velocity: "0.0714",
      Confidence: "Medium",
      Health: "OnTrack",
      Explanation: "Метод: шаги. За 14 дней закрыто 1; осталось 1.",
    },
  ],
};

function renderScreen(user: CurrentUserResponse, stage: StageDetail = STAGE) {
  const Stub = createRoutesStub([
    {
      path: "/stages/:id",
      Component: Stage,
      HydrateFallback: () => null,
      loader: () => ({ user, stage, developers: [DEVELOPER] }),
      action: () => ({ ok: "ok" }),
    },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={[`/stages/${STAGE.Id}`]} />
    </MantineProvider>,
  );
}

describe("экран «Стадия»", () => {
  it("показывает факты, историю и формы для тимлида", async () => {
    renderScreen(LEAD);

    expect(
      await screen.findByRole("heading", { name: "Печатные формы" }),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/ветка: stage\/02c-pechatnye-formy/),
    ).toBeInTheDocument();
    expect(screen.getAllByText("В работе").length).toBeGreaterThan(0);
    expect(screen.getByText("1 ч 28 мин")).toBeInTheDocument();
    expect(screen.getByText("160")).toBeInTheDocument();
    expect(
      screen.getByText(
        "План не задан: создайте черновик, заполните шаги и утвердите его.",
      ),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Создать план" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Сменить статус" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Сменить статус" }),
    ).toBeInTheDocument();
  });

  it("показывает план / факт, ETA и историю прогноза", async () => {
    renderScreen(LEAD, STAGE_WITH_FACT);

    expect(
      await screen.findByRole("heading", { name: "План / факт" }),
    ).toBeInTheDocument();
    expect(screen.getByText(/базовый план v1/)).toBeInTheDocument();
    expect(screen.getAllByText("08.12.2026").length).toBeGreaterThan(0);
    expect(screen.getAllByText("Средняя").length).toBeGreaterThan(0);
    expect(screen.getByText(/Метод: шаги/)).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "История прогноза" }),
    ).toBeInTheDocument();
    expect(screen.getByText("02.12.2026")).toBeInTheDocument();
  });

  it("разработчик видит карточку без форм изменения", async () => {
    renderScreen({ ...LEAD, Role: "Developer" });

    expect(
      await screen.findByRole("heading", { name: "Печатные формы" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("heading", { name: "Сменить статус" }),
    ).toBeNull();
    expect(
      screen.queryByRole("heading", { name: "Изменить стадию" }),
    ).toBeNull();
    expect(
      screen.getByText(
        "Изменять стадию может тимлид, руководитель или администратор. Факты доступны всем участникам.",
      ),
    ).toBeInTheDocument();
  });
});
