import { describe, expect, it } from "vitest";

import { menuItems } from "./menu";

describe("меню по роли", () => {
  it("администратор видит разделы и пользователей", () => {
    expect(menuItems("Admin").map((item) => item.label)).toEqual([
      "Обзор",
      "Проекты",
      "Unmapped",
      "Планы",
      "Занятость",
      "План / факт",
      "Агенты",
      "Пользователи",
      "Безопасность",
      "Мой профиль",
    ]);
  });

  it("разработчик не видит пользователей и безопасности", () => {
    const labels = menuItems("Developer").map((item) => item.label);
    expect(labels).not.toContain("Пользователи");
    expect(labels).not.toContain("Безопасность");
    expect(labels).toEqual([
      "Обзор",
      "Проекты",
      "Unmapped",
      "Планы",
      "Занятость",
      "План / факт",
      "Агенты",
      "Мой профиль",
    ]);
  });
});
