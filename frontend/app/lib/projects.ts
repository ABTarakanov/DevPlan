import type { ProjectStatus, StageStatus } from "~/api/generated";

export const PROJECT_STATUS_LABELS: Record<ProjectStatus, string> = {
  Active: "Активен",
  Archived: "Архив",
};

export const PROJECT_STATUS_COLORS: Record<ProjectStatus, string> = {
  Active: "green",
  Archived: "gray",
};

export const STAGE_STATUS_LABELS: Record<StageStatus, string> = {
  NotStarted: "Не начата",
  Draft: "Заготовка",
  InProgress: "В работе",
  AwaitingAcceptance: "Ждёт приёмки",
  AcceptanceIssues: "Замечания приёмки",
  Closed: "Закрыта",
  PartiallyClosed: "Закрыта частично",
  Cancelled: "Отменена",
};

export const STAGE_STATUS_COLORS: Record<StageStatus, string> = {
  NotStarted: "gray",
  Draft: "blue",
  InProgress: "green",
  AwaitingAcceptance: "yellow",
  AcceptanceIssues: "orange",
  Closed: "teal",
  PartiallyClosed: "lime",
  Cancelled: "red",
};

export const STAGE_STATUS_OPTIONS = (
  Object.keys(STAGE_STATUS_LABELS) as StageStatus[]
).map((value) => ({ value, label: STAGE_STATUS_LABELS[value] }));

/** Роли, которым доступно создание и изменение справочников. */
export function canManageProjects(role: string): boolean {
  return role === "Admin" || role === "Manager";
}

export function canManageStages(role: string): boolean {
  return role === "Admin" || role === "Manager" || role === "TechLead";
}
