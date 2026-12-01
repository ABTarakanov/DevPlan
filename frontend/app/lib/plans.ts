import type {
  PlannedTokensBasis,
  StagePlanStatus,
  StageStepStatus,
} from "~/api/generated";

export const PLAN_STATUS_LABELS: Record<StagePlanStatus, string> = {
  Draft: "Черновик",
  Active: "Активен",
  Archived: "Архив",
};

export const PLAN_STATUS_COLORS: Record<StagePlanStatus, string> = {
  Draft: "blue",
  Active: "green",
  Archived: "gray",
};

export const STEP_STATUS_LABELS: Record<StageStepStatus, string> = {
  Planned: "Запланирован",
  InProgress: "В работе",
  Done: "Готов",
  Cancelled: "Отменён",
};

export const STEP_STATUS_COLORS: Record<StageStepStatus, string> = {
  Planned: "gray",
  InProgress: "blue",
  Done: "green",
  Cancelled: "red",
};

export const STEP_STATUS_OPTIONS = (
  Object.keys(STEP_STATUS_LABELS) as StageStepStatus[]
).map((value) => ({ value, label: STEP_STATUS_LABELS[value] }));

export const TOKENS_BASIS_LABELS: Record<PlannedTokensBasis, string> = {
  Total: "Всего",
  Io: "Input + output",
};

/** Утверждают и создают версии плана администратор, руководитель и тимлид. */
export function canManagePlans(role: string): boolean {
  return role === "Admin" || role === "Manager" || role === "TechLead";
}

/** Процент из контракта приходит строкой; `null` означает «шагов нет», а не ноль. */
export function progressValue(value?: string | null): number | null {
  if (value === null || value === undefined || value === "") return null;
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : null;
}
