// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import type { AuditResponse } from "~/api/generated";

import Audit from "./audit";

const AUDIT: AuditResponse = {
  GeneratedAt: "2026-12-02T10:00:00+00:00",
  Items: [
    {
      Id: "00000000-0000-0000-0000-000000000001",
      CreatedAt: "2026-12-02T09:00:00+00:00",
      ActorId: "00000000-0000-0000-0000-000000000002",
      ActorName: "Администратор",
      Action: "report.export",
      EntityType: "Report",
      EntityId: null,
      Before: null,
      After: '{"kind":"Project"}',
      Ip: "127.0.0.1",
    },
  ],
  Page: 1,
  PageSize: 50,
  Total: 1,
};

function renderScreen() {
  const Stub = createRoutesStub([
    {
      path: "/audit",
      Component: Audit,
      HydrateFallback: () => null,
      loader: () => ({
        audit: AUDIT,
        actions: ["report.export"],
        entityTypes: ["Report"],
        filters: { action: "", entityType: "", actorId: "", from: "", to: "" },
      }),
    },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/audit"]} />
    </MantineProvider>,
  );
}

describe("экран «Аудит»", () => {
  it("показывает записи и фильтры", async () => {
    renderScreen();

    expect(
      await screen.findByRole("heading", { name: "Аудит" }),
    ).toBeInTheDocument();
    expect(screen.getAllByText("report.export").length).toBeGreaterThan(0);
    expect(screen.getByText("Администратор")).toBeInTheDocument();
    expect(screen.getByText("127.0.0.1")).toBeInTheDocument();
    expect(screen.getByText("Всего записей")).toBeInTheDocument();
  });
});
