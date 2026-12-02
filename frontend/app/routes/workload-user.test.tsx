// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type {
  CurrentUserResponse,
  DeveloperWorkloadResponse,
  WorkloadDay,
  WorkloadTotals,
} from "~/api/generated";

import WorkloadUser from "./workload-user";

const LEAD: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000002",
  UserName: "lead",
  DisplayName: "Тимлид",
  Role: "TechLead",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

const DAY: WorkloadDay = {
  Date: "2026-11-30",
  ActiveMinutes: 60,
  ManualMinutes: 90,
  BusyMinutes: 150,
  CapacityMinutes: 240,
  AbsenceMinutes: 240,
  AvailableMinutes: 90,
  LoadPercent: "62.5",
  AiSharePercent: "40",
  TokensTotal: 4000,
  Sessions: 1,
  Turns: 2,
  Commits: 1,
  IsAbsent: true,
  AbsenceKind: "Vacation",
};

const TOTALS: WorkloadTotals = {
  From: "2026-11-30",
  To: "2026-12-01",
  ActiveMinutes: 60,
  ManualMinutes: 90,
  BusyMinutes: 150,
  CapacityMinutes: 240,
  AbsenceMinutes: 240,
  AvailableMinutes: 90,
  LoadPercent: "62.5",
  AiSharePercent: "40",
  TokensTotal: 4000,
  Sessions: 1,
  Turns: 2,
  Commits: 1,
  AbsentDays: 1,
};

const CARD: DeveloperWorkloadResponse = {
  UserId: "00000000-0000-0000-0000-000000000010",
  UserName: "developer",
  DisplayName: "Разработчик",
  Role: "Developer",
  TimeZone: "Europe/Moscow",
  CapacityMinutesPerDay: 480,
  Presence: "Online",
  Current: {
    ProjectId: "00000000-0000-0000-0000-000000000020",
    ProjectKey: "accounting",
    ProjectName: "Бухгалтерия",
    StageId: "00000000-0000-0000-0000-000000000030",
    StageKey: "03",
    StageTitle: "Планы",
    LastActivityAt: "2026-12-01T10:00:00+00:00",
  },
  LastActivityAt: "2026-12-01T10:00:00+00:00",
  AgentLastSeenAt: "2026-12-01T10:00:00+00:00",
  From: "2026-11-30",
  To: "2026-12-01",
  Today: { ...DAY, Date: "2026-12-01", IsAbsent: false, AbsenceKind: null },
  Totals: TOTALS,
  Days: [DAY],
  ManualEntries: [
    {
      Id: "00000000-0000-0000-0000-000000000040",
      UserId: "00000000-0000-0000-0000-000000000010",
      UserName: "developer",
      DisplayName: "Разработчик",
      ProjectId: "00000000-0000-0000-0000-000000000020",
      ProjectKey: "accounting",
      ProjectName: "Бухгалтерия",
      StageId: "00000000-0000-0000-0000-000000000030",
      StageKey: "03",
      StageTitle: "Планы",
      WorkDate: "2026-11-30",
      Minutes: 90,
      Category: "Meetings",
      Note: "Планирование",
      CanEdit: true,
      CreatedAt: "2026-11-30T10:00:00+00:00",
      UpdatedAt: "2026-11-30T10:00:00+00:00",
    },
  ],
  Absences: [
    {
      Id: "00000000-0000-0000-0000-000000000050",
      UserId: "00000000-0000-0000-0000-000000000010",
      UserName: "developer",
      DisplayName: "Разработчик",
      FromDate: "2026-11-30",
      ToDate: "2026-11-30",
      Type: "Vacation",
      MinutesPerDay: null,
      Note: "Отпуск",
      CanEdit: true,
      CreatedAt: "2026-11-30T10:00:00+00:00",
      UpdatedAt: "2026-11-30T10:00:00+00:00",
    },
  ],
  RecentSessions: [
    {
      Id: "00000000-0000-0000-0000-000000000060",
      ProjectId: "00000000-0000-0000-0000-000000000020",
      ProjectKey: "accounting",
      ProjectName: "Бухгалтерия",
      StageId: "00000000-0000-0000-0000-000000000030",
      StageKey: "03",
      StageTitle: "Планы",
      StartedAt: "2026-11-30T09:00:00+00:00",
      EndedAt: "2026-11-30T11:00:00+00:00",
      ActiveMinutes: 60,
      TokensTotal: 4000,
      IsFinal: true,
    },
  ],
  Stages: [
    {
      ProjectId: "00000000-0000-0000-0000-000000000020",
      ProjectKey: "accounting",
      ProjectName: "Бухгалтерия",
      StageId: "00000000-0000-0000-0000-000000000030",
      StageKey: "03",
      StageTitle: "Планы",
      FirstActivityAt: "2026-11-30T09:00:00+00:00",
      LastActivityAt: "2026-11-30T11:00:00+00:00",
      ActiveMinutes: 60,
      TokensTotal: 4000,
      Turns: 2,
    },
  ],
  CanEditManualTime: true,
  CanEditAbsences: true,
};

function renderScreen(card: DeveloperWorkloadResponse = CARD) {
  const Stub = createRoutesStub([
    {
      path: "/workload/:userId",
      Component: WorkloadUser,
      HydrateFallback: () => null,
      loader: () => ({
        user: LEAD,
        card,
        projects: [
          {
            Id: "00000000-0000-0000-0000-000000000020",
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
            CreatedAt: "2026-11-01T10:00:00+00:00",
          },
        ],
        stages: [
          {
            Id: "00000000-0000-0000-0000-000000000030",
            ProjectId: "00000000-0000-0000-0000-000000000020",
            ProjectKey: "accounting",
            ProjectName: "Бухгалтерия",
            Key: "03",
            Title: "Планы",
            Status: "InProgress",
            Branch: null,
            OwnerId: null,
            OwnerName: null,
            PlannedStart: null,
            PlannedEnd: null,
            ActualStart: null,
            ActualEnd: null,
            ArchivedAt: null,
            ArchiveReason: null,
            Turns: 2,
            ActiveSeconds: 3600,
            TokensTotal: 4000,
            Commits: 1,
            LastActivityAt: null,
            ActivePlan: null,
            LatestPlan: null,
          },
        ],
        range: { from: "2026-11-30", to: "2026-12-01" },
        canManage: true,
      }),
    },
    { path: "/workload", Component: () => null },
  ]);
  render(
    <MantineProvider>
      <Stub
        initialEntries={["/workload/00000000-0000-0000-0000-000000000010"]}
      />
    </MantineProvider>,
  );
}

describe("карточка сотрудника", () => {
  it("показывает дни, ручные отметки, отсутствия и сессии", async () => {
    renderScreen();

    expect(
      await screen.findByRole("heading", { name: "Разработчик" }),
    ).toBeInTheDocument();
    expect(screen.getAllByText("Онлайн").length).toBeGreaterThan(0);
    expect(screen.getByRole("heading", { name: "Дни" })).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Ручные отметки" }),
    ).toBeInTheDocument();
    expect(screen.getAllByDisplayValue("Планирование").length).toBeGreaterThan(
      0,
    );
    expect(screen.getAllByText("Отпуск").length).toBeGreaterThan(0);
    expect(screen.getByText("полный день")).toBeInTheDocument();
    expect(screen.getAllByText("завершена").length).toBeGreaterThan(0);
    expect(screen.getByRole("link", { name: "Планы" })).toHaveAttribute(
      "href",
      "/stages/00000000-0000-0000-0000-000000000030",
    );
    expect(
      screen.getByText(/не предназначены для расчёта зарплаты/),
    ).toBeInTheDocument();
  });

  it("без отметок и отсутствий показывает подсказки", async () => {
    renderScreen({
      ...CARD,
      ManualEntries: [],
      Absences: [],
      RecentSessions: [],
      Stages: [],
    });

    expect(
      await screen.findByText("Ручных отметок за период нет."),
    ).toBeInTheDocument();
    expect(screen.getByText(/Отсутствий за период нет/)).toBeInTheDocument();
    expect(screen.getByText("Сессий пока нет.")).toBeInTheDocument();
    expect(
      screen.getByText("Активности по стадиям пока нет."),
    ).toBeInTheDocument();
  });
});
