// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type {
  CurrentUserResponse,
  ProjectListItem,
  StageListItem,
  UnmappedItem,
} from "~/api/generated";

import Unmapped from "./unmapped";

const LEAD: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000002",
  UserName: "lead",
  DisplayName: "Тимлид",
  Role: "TechLead",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

const PROJECT: ProjectListItem = {
  Id: "00000000-0000-0000-0000-000000000010",
  Key: "accounting",
  Name: "Бухгалтерия",
  Status: "Active",
  OwnerName: "Тимлид",
  ActiveStages: 0,
  TotalStages: 0,
  Participants: 0,
  UnmappedCount: 1,
  CreatedAt: "2026-12-01T09:00:00Z",
};

const STAGE: StageListItem = {
  Id: "00000000-0000-0000-0000-000000000020",
  ProjectId: PROJECT.Id,
  ProjectKey: PROJECT.Key,
  ProjectName: PROJECT.Name,
  Key: "02c",
  Title: "Печатные формы",
  Status: "InProgress",
  Branch: "stage/02c-pechatnye-formy",
  Turns: 0,
  ActiveSeconds: 0,
  TokensTotal: 0,
  Commits: 0,
};

const ITEM: UnmappedItem = {
  RepositoryUrl: "https://git.example.test/accounting.git",
  Branch: "feature/no-stage",
  ProjectId: PROJECT.Id,
  ProjectKey: PROJECT.Key,
  ProjectName: PROJECT.Name,
  Turns: 4,
  TokensTotal: 1000,
  ActiveSeconds: 3600,
  Participants: [{ UserId: LEAD.Id, UserName: "lead", DisplayName: "Тимлид" }],
  FirstSeenAt: "2026-12-01T09:00:00Z",
  LastSeenAt: "2026-12-01T10:00:00Z",
};

function renderScreen(user: CurrentUserResponse) {
  const Stub = createRoutesStub([
    {
      path: "/unmapped",
      Component: Unmapped,
      HydrateFallback: () => null,
      loader: () => ({
        user,
        items: [ITEM],
        projects: [PROJECT],
        stages: [STAGE],
      }),
      action: () => ({ ok: "ok" }),
    },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/unmapped"]} />
    </MantineProvider>,
  );
}

describe("экран «Unmapped»", () => {
  it("тимлид видит ветку и действия разбора", async () => {
    renderScreen(LEAD);

    expect(
      await screen.findByRole("heading", { name: "Unmapped" }),
    ).toBeInTheDocument();
    expect(screen.getByText("feature/no-stage")).toBeInTheDocument();
    expect(screen.getByText("4")).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Привязать" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Создать и привязать" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Игнорировать ветку" }),
    ).toBeInTheDocument();
  });

  it("разработчик видит очередь без форм разбора", async () => {
    renderScreen({ ...LEAD, Role: "Developer" });

    expect(await screen.findByText("feature/no-stage")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Привязать" })).toBeNull();
    expect(
      screen.getByText(
        "Разбирать очередь может тимлид, руководитель или администратор. Вы видите список активности без привязки.",
      ),
    ).toBeInTheDocument();
  });
});
