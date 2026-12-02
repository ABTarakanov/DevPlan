import type {
  ReportExportFormat,
  ReportExportKind,
  UserRole,
} from "~/api/generated";
import { ROLE_LABELS } from "~/auth/menu";
import { isoDate } from "~/lib/workload";

// Отчёты используют те же подписи, цвета и разбор decimal-строк, что и план / факт.
export { formatNumber } from "~/lib/dates";
export {
  decimalValue,
  DEVIATION_COLORS,
  DEVIATION_LABELS,
  formatHours,
  formatPercent,
  formatSignedDays,
  formatSignedHours,
  formatSignedTokens,
  formatTokens,
  HEALTH_COLORS,
  HEALTH_LABELS,
  percentValue,
} from "~/lib/metrics";
export { formatMinutes } from "~/lib/workload";

/** Отчёты по проекту и внедрению ИИ видят тимлид и выше. */
export function canViewReports(role: UserRole): boolean {
  return role === "Admin" || role === "Manager" || role === "TechLead";
}

/** Роль из контракта приходит строкой: известные значения — по-русски, остальные как есть. */
export function roleLabel(role?: string | null): string {
  if (!role) return "—";
  return role in ROLE_LABELS ? ROLE_LABELS[role as UserRole] : role;
}

/** Период отчёта по умолчанию совпадает с API: последние 30 дней включая сегодня. */
export function defaultReportRange(): { from: string; to: string } {
  const to = new Date();
  const from = new Date();
  from.setDate(from.getDate() - 29);
  return { from: isoDate(from), to: isoDate(to) };
}

/** Ссылка на серверный экспорт отчёта; параметры повторяют контракт `/api/v1/reports/export`. */
export function reportExportHref(params: {
  kind: ReportExportKind;
  format: ReportExportFormat;
  projectId?: string;
  userId?: string;
  from?: string;
  to?: string;
  includeClosed?: boolean;
}): string {
  const search = new URLSearchParams({
    kind: params.kind,
    format: params.format,
  });
  if (params.projectId) search.set("projectId", params.projectId);
  if (params.userId) search.set("userId", params.userId);
  if (params.from) search.set("from", params.from);
  if (params.to) search.set("to", params.to);
  if (params.includeClosed !== undefined)
    search.set("includeClosed", params.includeClosed ? "true" : "false");
  return `/reports/export?${search.toString()}`;
}
