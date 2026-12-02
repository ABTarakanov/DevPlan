// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type {
  AlertItem,
  AlertsResponse,
  CurrentUserResponse,
} from "~/api/generated";

import Alerts from "./alerts";

const LEAD: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000002",
  UserName: "lead",
  DisplayName: "Тимлид",
  Role: "TechLead",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

const ALERT: AlertItem = {
  Id: "00000000-0000-0000-0000-000000000030",
  Type: "AtRisk",
  Severity: "Warning",
  EntityType: "Stage",
  EntityId: "00000000-0000-0000-0000-000000000020",
  Message: "Стадия «Планы» в риске: ETA позже срока.",
  Status: "Open",
  CreatedAt: "2026-12-02T09:00:00Z",
  UpdatedAt: "2026-12-02T09:00:00Z",
  AcknowledgedAt: null,
  AcknowledgedBy: null,
  AcknowledgedByName: null,
  ResolvedAt: null,
  ResolvedBy: null,
  ResolvedByName: null,
  Link: "/stages/00000000-0000-0000-0000-000000000020",
};

function renderScreen(alerts: AlertsResponse) {
  const Stub = createRoutesStub([
    {
      path: "/alerts",
      Component: Alerts,
      HydrateFallback: () => null,
      loader: () => ({ user: LEAD, alerts, status: "", type: "" }),
      action: () => ({ ok: "ok" }),
    },
    { path: "/stages/:id", Component: () => null },
    { path: "/agents", Component: () => null },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/alerts"]} />
    </MantineProvider>,
  );
}

describe("экран «Алерты»", () => {
  it("показывает фильтры и действия по открытому алерту", async () => {
    renderScreen({
      GeneratedAt: "2026-12-02T10:00:00Z",
      Items: [ALERT],
      Open: 1,
      Acknowledged: 0,
      Resolved: 0,
    });

    expect(
      await screen.findByRole("heading", { name: "Алерты" }),
    ).toBeInTheDocument();
    expect(screen.getByLabelText("Статус")).toBeInTheDocument();
    expect(screen.getByLabelText("Тип")).toBeInTheDocument();
    expect(screen.getByText(/Стадия «Планы» в риске/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Стадия" })).toHaveAttribute(
      "href",
      "/stages/00000000-0000-0000-0000-000000000020",
    );
    expect(
      screen.getByRole("button", { name: "Подтвердить" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Закрыть" })).toBeInTheDocument();
  });

  it("пустой список объясняет, почему алертов нет", async () => {
    renderScreen({
      GeneratedAt: "2026-12-02T10:00:00Z",
      Items: [],
      Open: 0,
      Acknowledged: 0,
      Resolved: 0,
    });

    expect(await screen.findByText(/Алертов нет\./)).toBeInTheDocument();
  });
});
