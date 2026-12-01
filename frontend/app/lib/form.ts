/** Текстовое поле формы; файл или отсутствие поля — пустая строка. */
export function formText(form: FormData, name: string): string {
  const value = form.get(name);
  return typeof value === "string" ? value : "";
}

/** Необязательное текстовое поле: пустая строка превращается в `undefined`. */
export function optionalText(form: FormData, name: string): string | undefined {
  const value = formText(form, name).trim();
  return value.length > 0 ? value : undefined;
}

/** Флажок: `on`/`1`/`true` — включён. */
export function formBool(form: FormData, name: string): boolean {
  const value = formText(form, name).toLowerCase();
  return value === "on" || value === "1" || value === "true";
}
