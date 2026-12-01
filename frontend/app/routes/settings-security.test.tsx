// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it, vi } from "vitest";

import type {
  CurrentUserResponse,
  SecuritySettingChangeResponse,
  SecuritySettingsResponse,
} from "~/api/generated";

import AppLayout from "./app-layout";
import SettingsSecurity, { action } from "./settings-security";

const OFF_BY_ADMIN: SecuritySettingChangeResponse = {
  ChangedAt: "2026-11-30T09:15:00Z",
  Source: "Interface",
  ChangedByName: "Администратор",
  Setting: "TwoFactorRequired",
  FromValue: true,
  ToValue: false,
};

const ON_BY_CONSOLE: SecuritySettingChangeResponse = {
  ChangedAt: "2026-11-30T10:00:00Z",
  Source: "Console",
  ChangedByName: null,
  Setting: "TwoFactorRequired",
  FromValue: false,
  ToValue: true,
};

function renderScreen(
  settings: SecuritySettingsResponse,
  history: SecuritySettingChangeResponse[] = [],
  action: (args: { request: Request }) => unknown = () => ({ ok: "ok" }),
) {
  const Stub = createRoutesStub([
    {
      path: "/settings/security",
      Component: SettingsSecurity,
      HydrateFallback: () => null,
      loader: () => ({ settings, history }),
      action,
    },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/settings/security"]} />
    </MantineProvider>,
  );
}

describe("экран «Безопасность»", () => {
  it("включённый фактор выключается только с подтверждением", async () => {
    const action = vi.fn(async ({ request }: { request: Request }) => {
      const form = await request.formData();
      return {
        ok: `intent=${form.get("intent") as string} confirm=${form.get("confirm") as string}`,
      };
    });
    renderScreen(
      { TwoFactorRequired: true, DevelopmentEnvironment: true },
      [],
      action,
    );

    expect(
      await screen.findByText(
        "Второй фактор при входе (код из приложения на телефоне)",
      ),
    ).toBeInTheDocument();
    expect(screen.getByText("включён")).toBeInTheDocument();
    const confirm = screen.getByLabelText(/Не выключайте в рабочей системе/);
    expect(confirm).toBeRequired();
    expect(
      screen.getByText(/Изменений не было: действует значение по умолчанию/),
    ).toBeInTheDocument();

    fireEvent.click(confirm);
    fireEvent.click(
      screen.getByRole("button", { name: "Выключить второй фактор" }),
    );
    expect(
      await screen.findByText("intent=off confirm=on"),
    ).toBeInTheDocument();
  });

  it("выключенный фактор включается кнопкой; в истории — кто, консоль и было → стало", async () => {
    renderScreen({ TwoFactorRequired: false, DevelopmentEnvironment: false }, [
      ON_BY_CONSOLE,
      OFF_BY_ADMIN,
    ]);

    expect(
      await screen.findByRole("button", { name: "Включить второй фактор" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("alert")).toHaveTextContent(
      "Вход только по логину и паролю.",
    );
    expect(screen.getByText(/а это рабочая система/)).toBeInTheDocument();
    const history = within(
      screen.getByRole("region", { name: "История изменений" }),
    );
    expect(history.getByText("консольная команда")).toBeInTheDocument();
    expect(history.getByText("Администратор")).toBeInTheDocument();
    expect(history.getByText("выключен → включён")).toBeInTheDocument();
    expect(history.getByText("включён → выключен")).toBeInTheDocument();
    expect(history.getByText("30.11.2026 12:15")).toBeInTheDocument();
  });
});

const ADMIN: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000001",
  UserName: "admin",
  DisplayName: "Администратор",
  Role: "Admin",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: false,
};

function renderLayout() {
  const Stub = createRoutesStub([
    {
      path: "/",
      Component: AppLayout,
      HydrateFallback: () => null,
      loader: () => ({ user: ADMIN }),
      children: [{ index: true, Component: () => <p>Главная</p> }],
    },
  ]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/"]} />
    </MantineProvider>,
  );
}

describe("шапка приложения", () => {
  it("не показывает предупреждение о втором факторе на всех экранах", async () => {
    renderLayout();

    expect(await screen.findByText("Главная", { selector: "p" })).toBeVisible();
    expect(screen.queryByRole("alert")).toBeNull();
  });
});

describe("действие экрана «Безопасность»", () => {
  async function run(body: string) {
    const request = new Request("http://localhost/settings/security", {
      method: "POST",
      headers: { "Content-Type": "application/x-www-form-urlencoded" },
      body,
    });
    // До вызова API — только разбор формы: контекст не нужен.
    const result = (await action({
      request,
      params: {},
      context: {},
    } as unknown as Parameters<typeof action>[0])) as unknown as {
      data: { error?: string };
      init: { status?: number } | null;
    };
    return result;
  }

  it("неизвестное действие — 400, а не «выключить»", async () => {
    const result = await run("intent=xyz&confirm=on");
    expect(result.init?.status).toBe(400);
    expect(result.data.error).toBe("Неизвестное действие.");
  });

  it("выключение без подтверждения — 400", async () => {
    const result = await run("intent=off");
    expect(result.init?.status).toBe(400);
  });
});
