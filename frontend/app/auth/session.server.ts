import { redirect, type RouterContextProvider } from "react-router";

import { apiContext } from "~/api/api.server";
import { type CurrentUserResponse, getAuthMe } from "~/api/generated";

/** Текущий пользователь или `null`, если сессии нет. */
export async function currentUser(
  context: Readonly<RouterContextProvider>,
): Promise<CurrentUserResponse | null> {
  const { data, response } = await getAuthMe({
    client: context.get(apiContext),
  });
  if (response?.status === 401) return null;
  if (!data) throw new Response("API недоступен.", { status: 502 });
  return data;
}

/**
 * Пользователь с полным входом (пароль и второй фактор; пока администратор выключил второй фактор — только пароль).
 * Нет сессии — на вход. Нет полного доступа: второй фактор не подключён — на подключение; подключён (администратор
 * включил фактор обратно, а сессия — по паролю) — на вход заново: шаг кода возможен только после пароля. Права на
 * данные проверяет API; это только маршрутизация экранов.
 */
export async function requireUser(
  context: Readonly<RouterContextProvider>,
): Promise<CurrentUserResponse> {
  const user = await currentUser(context);
  return routeUser(user);
}

/** Маршрутизация по сессии (без вызова API) — отдельно, чтобы проверялась тестами. */
export function routeUser(
  user: CurrentUserResponse | null,
): CurrentUserResponse {
  if (!user) throw redirect("/login");
  if (!user.FullAccess)
    throw redirect(user.TwoFactorEnabled ? "/login" : "/setup-2fa");
  return user;
}
