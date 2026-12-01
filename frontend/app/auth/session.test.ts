import { describe, expect, it } from "vitest";

import type { CurrentUserResponse } from "~/api/generated";

import { routeUser } from "./session.server";

const USER: CurrentUserResponse = {
  Id: "00000000-0000-0000-0000-000000000001",
  UserName: "admin",
  DisplayName: "Администратор",
  Role: "Admin",
  TwoFactorEnabled: true,
  FullAccess: true,
  TwoFactorRequired: true,
};

function redirectTarget(run: () => unknown): string | null {
  try {
    run();
    return null;
  } catch (error) {
    if (error instanceof Response) return error.headers.get("Location");
    throw error;
  }
}

describe("маршрутизация по сессии", () => {
  it("без сессии — на вход", () => {
    expect(redirectTarget(() => routeUser(null))).toBe("/login");
  });

  it("полный доступ — экраны открываются", () => {
    expect(routeUser(USER)).toBe(USER);
  });

  it("второй фактор выключен администратором — вход по паролю пускает без подключения", () => {
    const user = {
      ...USER,
      TwoFactorEnabled: false,
      FullAccess: true,
      TwoFactorRequired: false,
    };
    expect(routeUser(user)).toBe(user);
  });

  it("фактор не подключён и обязателен — на подключение", () => {
    expect(
      redirectTarget(() =>
        routeUser({ ...USER, TwoFactorEnabled: false, FullAccess: false }),
      ),
    ).toBe("/setup-2fa");
  });

  it("фактор подключён, но сессия по паролю (фактор включили обратно) — на вход заново", () => {
    expect(
      redirectTarget(() => routeUser({ ...USER, FullAccess: false })),
    ).toBe("/login");
  });
});
