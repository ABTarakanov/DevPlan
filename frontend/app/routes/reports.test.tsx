// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import type { ComponentType } from "react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type {
  AdoptionReportResponse,
  EmployeeReportResponse,
  ProjectReportResponse,
} from "~/api/generated";

import ReportEmployee from "./report-employee";
import ReportProject from "./report-project";
import Reports from "./reports";

const ADOPTION: AdoptionReportResponse = {
  GeneratedAt: "2026-12-02T10:00:00+00:00",
  From: "2026-11-03",
  To: "2026-12-02",
  Stages: 0,
  StagesWithAi: 0,
  StagesWithAiPercent: null,
  Tokens: 0,
  TokensPerAiStage: null,
  ActiveHours: "0",
  Sessions: 0,
  Projects: [],
};

const PROJECT_REPORT: ProjectReportResponse = {
  GeneratedAt: "2026-12-02T10:00:00+00:00",
  Project: {
    Id: "00000000-0000-0000-0000-000000000010",
    Key: "accounting",
    Name: "Бухгалтерия",
    Status: "Active",
    OwnerId: null,
    OwnerName: null,
    StartDate: null,
    DueDate: null,
    CreatedAt: "2026-11-01T10:00:00+00:00",
  },
  Summary: {
    Stages: 0,
    ClosedStages: 0,
    Participants: 0,
    PlannedTokens: 0,
    ActualTokens: 0,
    TokensPercent: null,
    PlannedActiveHours: "0",
    ActualActiveHours: "0",
    PlannedPeopleHours: "0",
    ActualPeopleHours: "0",
    Commits: 0,
  },
  Stages: [],
  Participants: [],
  RedmineLines: [],
};

const EMPLOYEE_REPORT: EmployeeReportResponse = {
  GeneratedAt: "2026-12-02T10:00:00+00:00",
  User: {
    Id: "00000000-0000-0000-0000-000000000020",
    UserName: "developer",
    DisplayName: "Разработчик",
    Role: "Developer",
    TimeZone: "Europe/Moscow",
    CapacityMinutesPerDay: 480,
  },
  From: "2026-11-03",
  To: "2026-12-02",
  Totals: {
    TokensTotal: 0,
    TokensInput: 0,
    TokensOutput: 0,
    TokensCacheCreation: 0,
    TokensCacheRead: 0,
    ActiveHours: "0",
    ManualMinutes: 0,
    PeopleHours: "0",
    Sessions: 0,
    Turns: 0,
    Commits: 0,
    ActiveDays: 0,
  },
  Days: [],
  Stages: [],
  RedmineLine: { Key: "developer", Title: "Разработчик", Text: "0 ч" },
};

function renderRoute(
  path: string,
  Component: ComponentType,
  loader: () => unknown,
  initial: string,
) {
  const Stub = createRoutesStub([
    {
      path,
      Component,
      HydrateFallback: () => null,
      loader,
    },
    { path: "/reports", Component: () => null },
    { path: "/stages/:id", Component: () => null },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={[initial]} />
    </MantineProvider>,
  );
}

describe("экраны отчётов", () => {
  it("обзор показывает внедрение ИИ и выбор отчётов", async () => {
    renderRoute(
      "/reports",
      Reports,
      () => ({
        projects: [],
        developers: [],
        adoption: ADOPTION,
        range: { from: ADOPTION.From, to: ADOPTION.To },
        projectId: "",
        userId: "",
      }),
      "/reports",
    );

    expect(
      await screen.findByRole("heading", { name: "Отчёты" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Внедрение ИИ")).toBeInTheDocument();
    expect(screen.getByText(/Выберите проект/)).toBeInTheDocument();
  });

  it("отчёт по проекту показывает сводку и экспорт", async () => {
    renderRoute(
      "/reports/project/:projectId",
      ReportProject,
      () => ({ report: PROJECT_REPORT, includeClosed: true }),
      "/reports/project/00000000-0000-0000-0000-000000000010",
    );

    expect(
      await screen.findByRole("heading", { name: "Бухгалтерия" }),
    ).toBeInTheDocument();
    expect(screen.getAllByText("Стадии").length).toBeGreaterThan(0);
    expect(screen.getByRole("link", { name: "CSV" })).toHaveAttribute(
      "href",
      expect.stringContaining("/reports/export?"),
    );
    expect(screen.getByText(/Строк Redmine нет/)).toBeInTheDocument();
  });

  it("отчёт по сотруднику показывает итоги и экспорт", async () => {
    renderRoute(
      "/reports/employee/:userId",
      ReportEmployee,
      () => ({
        report: EMPLOYEE_REPORT,
        range: { from: EMPLOYEE_REPORT.From, to: EMPLOYEE_REPORT.To },
      }),
      "/reports/employee/00000000-0000-0000-0000-000000000020",
    );

    expect(
      await screen.findByRole("heading", { name: "Разработчик" }),
    ).toBeInTheDocument();
    expect(screen.getByText("По дням")).toBeInTheDocument();
    expect(screen.getByText(/Активности за период нет/)).toBeInTheDocument();
  });
});
