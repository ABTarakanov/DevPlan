// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type { AgentListItem, CurrentUserResponse } from "~/api/generated";

import Agents, { action } from "./agents";

const ADMIN: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000001",
  UserName: "admin",
  DisplayName: "Администратор",
  Role: "Admin",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

const AGENT: AgentListItem = {
  id: "00000000-0000-0000-0000-000000000010",
  user_id: ADMIN.Id,
  user_name: "admin",
  display_name: "Администратор",
  machine_name: "DESKTOP-1",
  machine_id: "machine-1",
  os: "Windows 11",
  version: "0.1.0",
  status: "online",
  last_seen_at: "2026-12-01T10:00:00Z",
  last_heartbeat_at: "2026-12-01T10:00:00Z",
  created_at: "2026-12-01T09:00:00Z",
  token_prefix: "dp_agent_abc",
};

function renderScreen(
  user: CurrentUserResponse,
  agents: AgentListItem[],
  users: CurrentUserResponse[] = [],
) {
  const Stub = createRoutesStub([
    {
      path: "/agents",
      Component: Agents,
      HydrateFallback: () => null,
      loader: () => ({ user, agents, users }),
      action: () => ({ ok: "ok" }),
    },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/agents"]} />
    </MantineProvider>,
  );
}

describe("экран «Агенты»", () => {
  it("показывает устройство, статус и кнопку отзыва администратору", async () => {
    renderScreen(ADMIN, [AGENT]);

    expect(
      await screen.findByRole("heading", { name: "Агенты" }),
    ).toBeInTheDocument();
    expect(screen.getByText("DESKTOP-1")).toBeInTheDocument();
    expect(screen.getByText("онлайн")).toBeInTheDocument();
    expect(screen.getByText("dp_agent_abc")).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Отозвать" }),
    ).toBeInTheDocument();
    expect(screen.getByLabelText("Для пользователя")).toBeInTheDocument();
  });

  it("разработчик видит только своё устройство без отзыва и выбора пользователя", async () => {
    renderScreen({ ...ADMIN, Role: "Developer" }, [AGENT]);

    expect(await screen.findByText("DESKTOP-1")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Отозвать" })).toBeNull();
    expect(screen.queryByLabelText("Для пользователя")).toBeNull();
    expect(
      screen.getByRole("button", { name: "Получить код" }),
    ).toBeInTheDocument();
  });

  it("неизвестное действие и отзыв без id отклоняются до API", async () => {
    const request = new Request("http://localhost/agents", {
      method: "POST",
      headers: { "Content-Type": "application/x-www-form-urlencoded" },
      body: "intent=unknown",
    });
    const unknown = (await action({
      request,
      params: {},
      context: {},
    } as unknown as Parameters<typeof action>[0])) as unknown as {
      data: { error?: string };
      init: { status?: number } | null;
    };
    expect(unknown.init?.status).toBe(400);

    const revokeRequest = new Request("http://localhost/agents", {
      method: "POST",
      headers: { "Content-Type": "application/x-www-form-urlencoded" },
      body: "intent=revoke",
    });
    const revoke = (await action({
      request: revokeRequest,
      params: {},
      context: {},
    } as unknown as Parameters<typeof action>[0])) as unknown as {
      init: { status?: number } | null;
    };
    expect(revoke.init?.status).toBe(400);
  });
});
