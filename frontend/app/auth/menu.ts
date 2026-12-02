import type { UserRole } from "~/api/generated";
import { canViewPlanFact } from "~/lib/metrics";

export type MenuItem = { to: string; label: string };

/**
 * Меню по роли. Скрытый пункт — не защита: права проверяет API, меню их лишь повторяет.
 */
export function menuItems(role: UserRole): MenuItem[] {
  const items: MenuItem[] = [
    { to: "/", label: "Обзор" },
    { to: "/projects", label: "Проекты" },
    { to: "/unmapped", label: "Unmapped" },
    { to: "/plans", label: "Планы" },
    { to: "/workload", label: "Занятость" },
  ];
  // План / факт и алерты содержат проектные и индивидуальные метрики — только тимлид+.
  if (canViewPlanFact(role)) {
    items.push({ to: "/plan-fact", label: "План / факт" });
    items.push({ to: "/alerts", label: "Алерты" });
    items.push({ to: "/reports", label: "Отчёты" });
  }
  items.push({ to: "/agents", label: "Агенты" });
  if (role === "Admin") items.push({ to: "/users", label: "Пользователи" });
  // Второй фактор при входе — только администратор.
  if (role === "Admin")
    items.push({ to: "/settings/security", label: "Безопасность" });
  if (role === "Admin")
    items.push({ to: "/settings/forecast", label: "Пороги прогноза" });
  if (role === "Admin") items.push({ to: "/audit", label: "Аудит" });
  if (role === "Admin")
    items.push({ to: "/settings/retention", label: "Хранение данных" });
  items.push({ to: "/profile", label: "Мой профиль" });
  return items;
}

export const ROLE_LABELS: Record<UserRole, string> = {
  Admin: "Администратор",
  Manager: "Руководитель",
  TechLead: "Тимлид",
  Developer: "Разработчик",
  Viewer: "Наблюдатель",
};
