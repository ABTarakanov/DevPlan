import { describe, expect, it } from "vitest";

import { menuItems } from "./menu";

describe("меню по роли", () => {
  it("администратор видит разделы, пользователей, безопасность и пороги", () => {
    expect(menuItems("Admin").map((item) => item.label)).toEqual([
      "Обзор",
      "Проекты",
      "Unmapped",
      "Планы",
      "Занятость",
      "План / факт",
      "Алерты",
      "Отчёты",
      "Агенты",
      "Пользователи",
      "Безопасность",
      "Пороги прогноза",
      "Аудит",
      "Хранение данных",
      "Мой профиль",
    ]);
  });

  it("разработчик не видит план / факт, алерты, пользователей и настройки", () => {
    const labels = menuItems("Developer").map((item) => item.label);
    expect(labels).toEqual([
      "Обзор",
      "Проекты",
      "Unmapped",
      "Планы",
      "Занятость",
      "Агенты",
      "Мой профиль",
    ]);
  });

  it("тимлид видит план / факт, алерты и отчёты, но не админские настройки", () => {
    const labels = menuItems("TechLead").map((item) => item.label);
    expect(labels).toContain("План / факт");
    expect(labels).toContain("Алерты");
    expect(labels).toContain("Отчёты");
    expect(labels).not.toContain("Пользователи");
    expect(labels).not.toContain("Безопасность");
    expect(labels).not.toContain("Пороги прогноза");
    expect(labels).not.toContain("Аудит");
    expect(labels).not.toContain("Хранение данных");
  });
});
