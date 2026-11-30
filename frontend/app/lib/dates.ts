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

export function formatDateTime(iso: string): string {
  return DATE_TIME.format(new Date(iso)).replace(",", "");
}
