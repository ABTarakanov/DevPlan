// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type {
  CurrentUserResponse,
  DeveloperListItem,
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
};

function renderScreen(user: CurrentUserResponse) {
  const Stub = createRoutesStub([
    {
      path: "/stages/:id",
      Component: Stage,
      HydrateFallback: () => null,
      loader: () => ({ user, stage: STAGE, developers: [DEVELOPER] }),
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
