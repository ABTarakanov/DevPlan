// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type {
  CurrentUserResponse,
  DeveloperListItem,
  StageDetail,
  StageListItem,
  StagePlanDetail,
} from "~/api/generated";

import Plan from "./plan";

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

const ACTIVE_PLAN: StagePlanDetail = {
  Id: "00000000-0000-0000-0000-000000000040",
  StageId: "00000000-0000-0000-0000-000000000020",
  Version: 2,
  Status: "Active",
  DueDate: "2026-12-20",
  PlannedTokens: 1_000_000,
  PlannedTokensBasis: "Total",
  PlannedActiveHours: "12.50",
  PlannedPeopleHours: "24.00",
  PlannedCalendarDays: 15,
  IsBaseline: false,
  TotalSteps: 2,
  CompletedSteps: 1,
  ProgressPercent: "50.00",
  Note: "План стадии",
  ChangeReason: "Уточнили оценки после ревью",
  SourcePlanId: null,
  CreatedBy: LEAD.Id,
  CreatedByName: "Тимлид",
  CreatedAt: "2026-12-01T09:00:00Z",
  ApprovedBy: LEAD.Id,
  ApprovedByName: "Тимлид",
  ApprovedAt: "2026-12-01T10:00:00Z",
  ArchivedAt: null,
  ArchiveReason: null,
  Steps: [
    {
      Id: "00000000-0000-0000-0000-000000000050",
      PlanId: "00000000-0000-0000-0000-000000000040",
      Seq: 1,
      Title: "Модель и миграция",
      EstimateTokens: 100_000,
      EstimateHours: "3.50",
      AssigneeId: null,
      AssigneeName: null,
      Status: "Done",
      CompletedAt: "2026-12-01T11:00:00Z",
      CompletedBy: LEAD.Id,
      CompletedByName: "Тимлид",
    },
    {
      Id: "00000000-0000-0000-0000-000000000051",
      PlanId: "00000000-0000-0000-0000-000000000040",
      Seq: 2,
      Title: "API и интерфейс",
      EstimateTokens: 200_000,
      EstimateHours: "5.00",
      AssigneeId: null,
      AssigneeName: null,
      Status: "InProgress",
      CompletedAt: null,
      CompletedBy: null,
      CompletedByName: null,
    },
  ],
};

const DRAFT_PLAN: StagePlanDetail = {
  ...ACTIVE_PLAN,
  Id: "00000000-0000-0000-0000-000000000042",
  Version: 3,
  Status: "Draft",
  IsBaseline: false,
  CompletedSteps: 0,
  ProgressPercent: "0.00",
  ApprovedBy: null,
  ApprovedByName: null,
  ApprovedAt: null,
  ChangeReason: null,
  Steps: ACTIVE_PLAN.Steps.map((step) => ({
    ...step,
    Status: "Planned",
    CompletedAt: null,
    CompletedBy: null,
    CompletedByName: null,
  })),
};

const STAGE: StageDetail = {
  Id: "00000000-0000-0000-0000-000000000020",
  ProjectId: "00000000-0000-0000-0000-000000000010",
  ProjectKey: "accounting",
  ProjectName: "Бухгалтерия",
  Key: "03",
  Number: 3,
  Title: "Планы",
  Status: "InProgress",
  Branch: "stage/03-plany",
  OwnerId: LEAD.Id,
  OwnerName: "Тимлид",
  PlannedStart: "2026-12-01",
  PlannedEnd: "2026-12-20",
  ActualStart: "2026-12-01T09:00:00Z",
  ActualEnd: null,
  CreatedAt: "2026-12-01T08:00:00Z",
  UpdatedAt: "2026-12-01T10:00:00Z",
  ArchivedAt: null,
  ArchiveReason: null,
  Facts: {
    Sessions: 1,
    Turns: 4,
    ActiveSeconds: 1800,
    WaitSeconds: 0,
    BreakSeconds: 0,
    TokensInput: 10,
    TokensOutput: 20,
    TokensCacheCreation: 0,
    TokensCacheRead: 0,
    TokensTotal: 30,
    Commits: 1,
    LastActivityAt: null,
  },
  Models: [],
  Participants: [],
  Commits: [],
  History: [],
  ActivePlan: ACTIVE_PLAN,
  LatestPlan: ACTIVE_PLAN,
  CanUpdateSteps: true,
  ForecastHistory: [],
};

const PROJECT_STAGE: StageListItem = {
  Id: STAGE.Id,
  ProjectId: STAGE.ProjectId,
  ProjectKey: STAGE.ProjectKey,
  ProjectName: STAGE.ProjectName,
  Key: STAGE.Key,
  Number: STAGE.Number,
  Title: STAGE.Title,
  Status: STAGE.Status,
  Branch: STAGE.Branch,
  OwnerId: STAGE.OwnerId,
  OwnerName: STAGE.OwnerName,
  PlannedStart: STAGE.PlannedStart,
  PlannedEnd: STAGE.PlannedEnd,
  ActualStart: STAGE.ActualStart,
  ActualEnd: STAGE.ActualEnd,
  ArchivedAt: STAGE.ArchivedAt,
  ArchiveReason: STAGE.ArchiveReason,
  Turns: STAGE.Facts.Turns,
  ActiveSeconds: STAGE.Facts.ActiveSeconds,
  TokensTotal: STAGE.Facts.TokensTotal,
  Commits: STAGE.Facts.Commits,
  LastActivityAt: STAGE.Facts.LastActivityAt,
  ActivePlan: ACTIVE_PLAN,
  LatestPlan: ACTIVE_PLAN,
};

function renderScreen(
  user: CurrentUserResponse,
  stage: StageDetail,
  plans: StagePlanDetail[],
  initialEntry = `/plans/${stage.Id}`,
) {
  const Stub = createRoutesStub([
    {
      path: "/plans/:stageId",
      Component: Plan,
      HydrateFallback: () => null,
      loader: () => ({
        user,
        stage,
        plans,
        projectStages: [PROJECT_STAGE],
        developers: [DEVELOPER],
      }),
      action: () => ({ ok: "ok" }),
    },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={[initialEntry]} />
    </MantineProvider>,
  );
}

describe("экран «План стадии»", () => {
  it("показывает активную версию, шаги и формы для тимлида", async () => {
    renderScreen(LEAD, STAGE, [ACTIVE_PLAN]);

    expect(
      await screen.findByRole("heading", { name: "Планы" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Оценки версии v2" }),
    ).toBeInTheDocument();
    expect(screen.getByText("50 %")).toBeInTheDocument();
    expect(screen.getByText("Модель и миграция")).toBeInTheDocument();
    expect(screen.getByText("API и интерфейс")).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Новый черновик" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Копировать план" }),
    ).toBeInTheDocument();
    expect(screen.getAllByRole("button", { name: "ОК" }).length).toBe(2);
  });

  it("черновик можно утвердить с причиной замены активного плана", async () => {
    renderScreen(
      LEAD,
      STAGE,
      [DRAFT_PLAN, ACTIVE_PLAN],
      `/plans/${STAGE.Id}?plan=${DRAFT_PLAN.Id}`,
    );

    expect(
      await screen.findByRole("heading", { name: "Утвердить черновик v3" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Редактировать черновик v3" }),
    ).toBeInTheDocument();
    expect(screen.getByDisplayValue("План стадии")).toBeInTheDocument();
    expect(screen.getByLabelText(/Причина изменения/)).toBeInTheDocument();
    expect(
      screen.getByText(/Активный план v2 уйдёт в архив/),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Утвердить план" }),
    ).toBeInTheDocument();
  });

  it("наблюдатель видит план без форм изменения", async () => {
    renderScreen(
      { ...LEAD, Role: "Viewer" },
      { ...STAGE, CanUpdateSteps: false },
      [ACTIVE_PLAN],
    );

    expect(
      await screen.findByRole("heading", { name: "Оценки версии v2" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("heading", { name: "Новый черновик" }),
    ).toBeNull();
    expect(screen.queryByRole("button", { name: "ОК" })).toBeNull();
    expect(
      screen.getByText(/Создавать и утверждать версии плана/),
    ).toBeInTheDocument();
  });
});
