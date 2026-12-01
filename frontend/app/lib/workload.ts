import type {
  AbsenceType,
  ManualTimeCategory,
  UserRole,
  WorkloadPresence,
} from "~/api/generated";

export const PRESENCE_LABELS: Record<WorkloadPresence, string> = {
  Online: "Онлайн",
  Idle: "Простой",
  Offline: "Офлайн",
  Absent: "Отсутствует",
};

export const PRESENCE_COLORS: Record<WorkloadPresence, string> = {
  Online: "green",
  Idle: "yellow",
  Offline: "gray",
  Absent: "blue",
};

export const MANUAL_CATEGORY_LABELS: Record<ManualTimeCategory, string> = {
  Meetings: "Встречи",
  Review: "Ревью",
  ManualDevelopment: "Ручная разработка",
  Acceptance: "Приёмка",
  Administration: "Административное",
  Other: "Другое",
};

export const MANUAL_CATEGORY_OPTIONS = (
  Object.keys(MANUAL_CATEGORY_LABELS) as ManualTimeCategory[]
).map((value) => ({ value, label: MANUAL_CATEGORY_LABELS[value] }));

export const ABSENCE_TYPE_LABELS: Record<AbsenceType, string> = {
  Vacation: "Отпуск",
  SickLeave: "Больничный",
  DayOff: "Отгул",
  Training: "Обучение",
  Other: "Другое",
};

export const ABSENCE_TYPE_OPTIONS = (
  Object.keys(ABSENCE_TYPE_LABELS) as AbsenceType[]
).map((value) => ({ value, label: ABSENCE_TYPE_LABELS[value] }));

export const ABSENCE_TYPE_COLORS: Record<AbsenceType, string> = {
  Vacation: "blue",
  SickLeave: "orange",
  DayOff: "gray",
  Training: "violet",
  Other: "grape",
};

/** Загрузку команды видит тимлид и выше; сотрудник видит только свою карточку. */
export function canViewTeam(role: UserRole): boolean {
  return role === "Admin" || role === "Manager" || role === "TechLead";
}

/** Минуты в «2 ч 30 мин»; ноль — «0 мин». */
export function formatMinutes(minutes: number): string {
  const total = Math.max(0, Math.round(minutes));
  const hours = Math.floor(total / 60);
  const rest = total % 60;
  if (hours === 0) return `${String(rest)} мин`;
  return rest === 0
    ? `${String(hours)} ч`
    : `${String(hours)} ч ${String(rest)} мин`;
}

/** Процент из контракта приходит строкой; null — нет данных (нулевая ёмкость). */
export function percentValue(value: string | null | undefined): number | null {
  if (value === null || value === undefined || value === "") return null;
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : null;
}

/** Цвет загрузки: до 85 % — норма, 85–100 — плотно, выше — перегрузка. */
export function loadColor(percent: number | null): string {
  if (percent === null) return "gray";
  if (percent < 85) return "green";
  if (percent <= 100) return "yellow";
  if (percent <= 120) return "orange";
  return "red";
}

export function formatPercent(percent: number | null): string {
  if (percent === null) return "—";
  const value = percent.toFixed(percent % 1 === 0 ? 0 : 1).replace(".", ",");
  return `${value} %`;
}

/** Локальная дата в ISO (`2026-12-01`) без сдвига часового пояса. */
export function isoDate(date: Date): string {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, "0");
  const day = String(date.getDate()).padStart(2, "0");
  return [String(year), month, day].join("-");
}

/** Диапазон по умолчанию: последние семь дней включая сегодня. */
export function defaultRange(): { from: string; to: string } {
  const to = new Date();
  const from = new Date();
  from.setDate(from.getDate() - 6);
  return { from: isoDate(from), to: isoDate(to) };
}
