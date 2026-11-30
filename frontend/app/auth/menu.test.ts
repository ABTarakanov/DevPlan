import { describe, expect, it } from "vitest";

import { menuItems } from "./menu";

describe("меню по роли", () => {
  it("администратор видит разделы и пользователей", () => {
    expect(menuItems("Admin").map((item) => item.label)).toEqual([
      "Обзор",
      "Проекты",
      "Планы",
      "Занятость",
      "План / факт",
      "Пользователи",
      "Мой профиль",
    ]);
  });

  it("разработчик не видит пользователей", () => {
    const labels = menuItems("Developer").map((item) => item.label);
    expect(labels).not.toContain("Пользователи");
    expect(labels).toEqual([
      "Обзор",
      "Проекты",
      "Планы",
      "Занятость",
      "План / факт",
      "Мой профиль",
    ]);
  });
});
