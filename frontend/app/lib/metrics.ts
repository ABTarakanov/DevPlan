import type {
  AlertSeverity,
  AlertStatus,
  AlertType,
  ForecastConfidence,
  ForecastMethod,
  PlanFactDeviation,
  StageHealth,
  UserRole,
} from "~/api/generated";
import { formatNumber } from "~/lib/dates";

export const HEALTH_LABELS: Record<StageHealth, string> = {
  OnTrack: "В графике",
  AtRisk: "Риск",
  Overdue: "Просрочено",
  NoDue: "Нет срока",
  Done: "Закрыта",
  NoData: "Нет данных",
};

export const HEALTH_COLORS: Record<StageHealth, string> = {
  OnTrack: "green",
  AtRisk: "yellow",
  Overdue: "red",
  NoDue: "gray",
  Done: "teal",
  NoData: "gray",
};

export const DEVIATION_LABELS: Record<PlanFactDeviation, string> = {
  OnTrack: "В норме",
  Warning: "Предупреждение",
  Critical: "Критично",
  NoPlan: "Плана нет",
};

export const DEVIATION_COLORS: Record<PlanFactDeviation, string> = {
  OnTrack: "green",
  Warning: "yellow",
  Critical: "red",
  NoPlan: "gray",
};

export const FORECAST_METHOD_LABELS: Record<ForecastMethod, string> = {
  Steps: "Шаги",
  Tokens: "Токены",
  Closed: "Закрыта",
  NoData: "Нет данных",
};

export const CONFIDENCE_LABELS: Record<ForecastConfidence, string> = {
  High: "Высокая",
  Medium: "Средняя",
  Low: "Низкая",
};

export const CONFIDENCE_COLORS: Record<ForecastConfidence, string> = {
  High: "teal",
  Medium: "yellow",
  Low: "gray",
};

export const ALERT_TYPE_LABELS: Record<AlertType, string> = {
  AtRisk: "Риск",
  Overdue: "Просрочка",
  Idle: "Простой",
  AgentOffline: "Агент офлайн",
  TokenSpike: "Всплеск токенов",
};

export const ALERT_SEVERITY_LABELS: Record<AlertSeverity, string> = {
  Info: "Инфо",
  Warning: "Предупреждение",
  Critical: "Критично",
};

export const ALERT_SEVERITY_COLORS: Record<AlertSeverity, string> = {
  Info: "blue",
  Warning: "yellow",
  Critical: "red",
};

export const ALERT_STATUS_LABELS: Record<AlertStatus, string> = {
  Open: "Открыт",
  Acknowledged: "Подтверждён",
  Resolved: "Закрыт",
};

export const ALERT_STATUS_COLORS: Record<AlertStatus, string> = {
  Open: "red",
  Acknowledged: "yellow",
  Resolved: "green",
};

/** План / факт и прогноз видят тимлид и выше. */
export function canViewPlanFact(role: UserRole): boolean {
  return role === "Admin" || role === "Manager" || role === "TechLead";
}

/** Десятичные проценты приходят строкой; пустое значение — «нет данных». */
export function decimalValue(value?: string | null): number | null {
  if (value === null || value === undefined || value === "") return null;
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : null;
}

/** Процент без лишних нулей: 50 → «50 %», 41.67 → «41,7 %». */
export function formatPercent(value?: string | null): string {
  const parsed = decimalValue(value);
  if (parsed === null) return "—";
  const text = parsed.toFixed(parsed % 1 === 0 ? 0 : 1).replace(".", ",");
  return `${text} %`;
}

/** Знаковая разница в процентах: «+12,5 п.п.» / «−3 п.п.». */
export function formatDelta(value?: string | null): string {
  const parsed = decimalValue(value);
  if (parsed === null) return "—";
  const sign = parsed > 0 ? "+" : parsed < 0 ? "−" : "";
  const text = Math.abs(parsed)
    .toFixed(parsed % 1 === 0 ? 0 : 1)
    .replace(".", ",");
  return `${sign}${text} п.п.`;
}

/** Процент из контракта как число; пустое значение — «нет данных». */
export function percentValue(value?: string | null): number | null {
  return decimalValue(value);
}

/** Токены с разделителями разрядов. */
export function formatTokens(value?: number | null): string {
  return value === null || value === undefined ? "—" : formatNumber(value);
}

/** Часы из контракта приходят строкой: «12.50» → «12,5 ч». */
export function formatHours(value?: string | number | null): string {
  const parsed =
    typeof value === "number"
      ? Number.isFinite(value)
        ? value
        : null
      : decimalValue(value);
  if (parsed === null) return "—";
  const text = new Intl.NumberFormat("ru-RU", {
    maximumFractionDigits: 2,
  }).format(parsed);
  return `${text} ч`;
}

/** Знаковая разница часов: «+2,5 ч» / «−1 ч». */
export function formatSignedHours(value?: string | null): string {
  const parsed = decimalValue(value);
  if (parsed === null) return "—";
  const sign = parsed > 0 ? "+" : parsed < 0 ? "−" : "";
  return `${sign}${formatHours(Math.abs(parsed))}`;
}

/** Знаковая разница токенов: «+1 500» / «−200». */
export function formatSignedTokens(value?: number | null): string {
  if (value === null || value === undefined) return "—";
  const sign = value > 0 ? "+" : value < 0 ? "−" : "";
  return `${sign}${formatNumber(Math.abs(value))}`;
}

/** Знаковая разница календарных дней: «+3 дн.» / «−1 дн.». */
export function formatSignedDays(value?: number | null): string {
  if (value === null || value === undefined) return "—";
  const sign = value > 0 ? "+" : value < 0 ? "−" : "";
  return `${sign}${String(Math.abs(value))} дн.`;
}

/** Скорость из прогноза: шаги или токены в день. */
export function formatVelocity(
  method: ForecastMethod,
  value?: string | null,
): string {
  const parsed = decimalValue(value);
  if (parsed === null) return "—";
  const text = new Intl.NumberFormat("ru-RU", {
    maximumFractionDigits: 2,
  }).format(parsed);
  if (method === "Steps") return `${text} шаг/день`;
  if (method === "Tokens") return `${text} ток./день`;
  return text;
}
