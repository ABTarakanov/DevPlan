/**
 * Дата и время для интерфейса: ДД.ММ.ГГГГ ЧЧ:ММ по Москве. Пояс задан явно — страница рисуется и на сервере,
 * и в браузере; без явного пояса они разошлись бы.
 */
const DATE_TIME = new Intl.DateTimeFormat("ru-RU", {
  timeZone: "Europe/Moscow",
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
  hour: "2-digit",
  minute: "2-digit",
});

const DATE = new Intl.DateTimeFormat("ru-RU", {
  timeZone: "Europe/Moscow",
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
});

export function formatDateTime(iso: string): string {
  return DATE_TIME.format(new Date(iso)).replace(",", "");
}

/** Дата без времени: `2026-12-01` → `01.12.2026`. */
export function formatDate(value: string): string {
  return DATE.format(new Date(`${value}T00:00:00Z`));
}

/** Длительность в секундах: «2 ч 33 мин», «45 сек». */
export function formatDuration(seconds: number): string {
  const total = Math.max(0, Math.round(seconds));
  const hours = Math.floor(total / 3600);
  const minutes = Math.floor((total % 3600) / 60);
  if (hours > 0) return `${String(hours)} ч ${String(minutes)} мин`;
  if (minutes > 0) return `${String(minutes)} мин`;
  return `${String(total)} сек`;
}

const NUMBER = new Intl.NumberFormat("ru-RU");

export function formatNumber(value: number): string {
  return NUMBER.format(value);
}
