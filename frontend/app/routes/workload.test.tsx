// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type {
  CurrentUserResponse,
  WorkloadDay,
  WorkloadMember,
  WorkloadTotals,
} from "~/api/generated";

import Workload from "./workload";

const LEAD: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000002",
  UserName: "lead",
  DisplayName: "Тимлид",
  Role: "TechLead",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

function day(date: string, overrides: Partial<WorkloadDay> = {}): WorkloadDay {
  return {
    Date: date,
    ActiveMinutes: 60,
    ManualMinutes: 120,
    BusyMinutes: 180,
    CapacityMinutes: 480,
    AbsenceMinutes: 0,
    AvailableMinutes: 300,
    LoadPercent: "37.5",
    AiSharePercent: "33.33",
    TokensTotal: 4000,
    Sessions: 1,
    Turns: 2,
    Commits: 1,
    IsAbsent: false,
    AbsenceKind: null,
    ...overrides,
  };
}

function totals(overrides: Partial<WorkloadTotals> = {}): WorkloadTotals {
  return {
    From: "2026-11-30",
    To: "2026-12-01",
    ActiveMinutes: 60,
    ManualMinutes: 120,
    BusyMinutes: 180,
    CapacityMinutes: 480,
    AbsenceMinutes: 0,
    AvailableMinutes: 300,
    LoadPercent: "37.5",
    AiSharePercent: "33.33",
    TokensTotal: 4000,
    Sessions: 1,
    Turns: 2,
    Commits: 1,
    AbsentDays: 0,
    ...overrides,
  };
}

function member(overrides: Partial<WorkloadMember> = {}): WorkloadMember {
  return {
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
    Today: day("2026-12-01"),
    Totals: totals(),
    Days: [day("2026-11-30"), day("2026-12-01")],
    ...overrides,
  };
}

function renderScreen(members: WorkloadMember[]) {
  const Stub = createRoutesStub([
    {
      path: "/workload",
      Component: Workload,
      HydrateFallback: () => null,
      loader: () => ({
        user: LEAD,
        team: {
          From: "2026-11-30",
          To: "2026-12-01",
          GeneratedAt: "2026-12-01T10:00:00+00:00",
          ProjectId: null,
          Members: members,
        },
        projects: [],
        range: { from: "2026-11-30", to: "2026-12-01" },
        projectId: "",
      }),
    },
    { path: "/workload/:userId", Component: () => null },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/workload"]} />
    </MantineProvider>,
  );
}

describe("экран «Занятость»", () => {
  it("показывает присутствие, текущую стадию и загрузку", async () => {
    renderScreen([member()]);

    expect(
      await screen.findByRole("heading", { name: "Занятость" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Разработчик" })).toHaveAttribute(
      "href",
      "/workload/00000000-0000-0000-0000-000000000010",
    );
    expect(screen.getAllByText("Онлайн").length).toBeGreaterThan(0);
    expect(screen.getByText("Планы")).toBeInTheDocument();
    expect(screen.getAllByText("37,5 %").length).toBeGreaterThan(0);
    expect(screen.getByText("ИИ 1 ч · вручную 2 ч")).toBeInTheDocument();
    expect(screen.getByText(/доля ИИ 33,3/)).toBeInTheDocument();
    expect(screen.getByText(/связь 01\.12\.2026/)).toBeInTheDocument();
    expect(
      screen.getByText(/не предназначены для расчёта зарплаты/),
    ).toBeInTheDocument();
  });

  it("показывает отсутствие и подсказку для пустой команды", async () => {
    renderScreen([
      member({
        Presence: "Absent",
        Today: day("2026-12-01", {
          IsAbsent: true,
          AbsenceKind: "Vacation",
          BusyMinutes: 0,
          ManualMinutes: 0,
          ActiveMinutes: 0,
          LoadPercent: null,
        }),
      }),
    ]);

    expect(await screen.findByText("Отсутствует")).toBeInTheDocument();
    expect(screen.getByText("Отпуск")).toBeInTheDocument();
  });

  it("без сотрудников показывает пояснение, а не пустую таблицу", async () => {
    renderScreen([]);

    expect(
      await screen.findByText(/нет сотрудников с активностью/),
    ).toBeInTheDocument();
  });
});
