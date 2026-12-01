// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { fireEvent, render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type {
  CurrentUserResponse,
  DeveloperListItem,
  ProjectListItem,
} from "~/api/generated";

import Projects, { action } from "./projects";

const ADMIN: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000001",
  UserName: "admin",
  DisplayName: "Администратор",
  Role: "Admin",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

const PROJECT: ProjectListItem = {
  Id: "00000000-0000-0000-0000-000000000010",
  Key: "accounting",
  Name: "Бухгалтерия",
  Status: "Active",
  OwnerId: ADMIN.Id,
  OwnerName: "Администратор",
  ActiveStages: 2,
  TotalStages: 3,
  Participants: 2,
  UnmappedCount: 1,
  LastActivityAt: "2026-12-01T10:00:00Z",
  CreatedAt: "2026-12-01T09:00:00Z",
};

const DEVELOPER: DeveloperListItem = {
  Id: ADMIN.Id,
  UserName: "admin",
  DisplayName: "Администратор",
  Role: "Admin",
  IsBlocked: false,
};

function renderScreen(
  user: CurrentUserResponse,
  projects: ProjectListItem[],
  developers: DeveloperListItem[] = [],
  routeAction: () => unknown = () => ({ ok: "ok" }),
) {
  const Stub = createRoutesStub([
    {
      path: "/projects",
      Component: Projects,
      HydrateFallback: () => null,
      loader: () => ({ user, projects, developers, q: "", status: "" }),
      action: routeAction,
    },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/projects"]} />
    </MantineProvider>,
  );
}

describe("экран «Проекты»", () => {
  it("показывает проект, стадии, unmapped и форму создания руководителю", async () => {
    renderScreen(ADMIN, [PROJECT], [DEVELOPER]);

    expect(
      await screen.findByRole("heading", { name: "Проекты" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Бухгалтерия")).toBeInTheDocument();
    expect(screen.getByText("accounting")).toBeInTheDocument();
    expect(screen.getByText("2 / 3")).toBeInTheDocument();
    expect(screen.getByText("1")).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Новый проект" }),
    ).toBeInTheDocument();
    expect(screen.getByPlaceholderText("accounting")).toBeInTheDocument();
  });

  it("показывает ошибку поля от API, а не только общий текст", async () => {
    renderScreen(ADMIN, [PROJECT], [DEVELOPER], () => ({
      error: "Проверьте введённые данные.",
      errors: {
        Key: "Ключ проекта: строчные латинские буквы, цифры и дефис.",
      },
    }));

    await screen.findByRole("heading", { name: "Проекты" });
    const form = screen
      .getByRole("button", { name: "Создать" })
      .closest("form");
    if (!form) throw new Error("Форма создания проекта не найдена.");
    fireEvent.submit(form);

    expect(
      (
        await screen.findAllByText(
          "Ключ проекта: строчные латинские буквы, цифры и дефис.",
        )
      ).length,
    ).toBeGreaterThan(0);
  });

  it("разработчик видит список без формы создания", async () => {
    renderScreen({ ...ADMIN, Role: "Developer" }, [PROJECT]);

    expect(await screen.findByText("Бухгалтерия")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Новый проект" })).toBeNull();
  });

  it("неизвестное действие отклоняется до API", async () => {
    const request = new Request("http://localhost/projects", {
      method: "POST",
      headers: { "Content-Type": "application/x-www-form-urlencoded" },
      body: "intent=unknown",
    });
    const result = (await action({
      request,
      params: {},
      context: {},
    } as unknown as Parameters<typeof action>[0])) as unknown as {
      init: { status?: number } | null;
    };
    expect(result.init?.status).toBe(400);
  });
});
