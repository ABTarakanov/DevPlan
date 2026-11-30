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
 * Пользователь с полным входом (пароль и второй фактор). Нет сессии — на вход; второй фактор не подключён —
 * на подключение. Права на данные проверяет API; это только маршрутизация экранов.
 */
export async function requireUser(
  context: Readonly<RouterContextProvider>,
): Promise<CurrentUserResponse> {
  const user = await currentUser(context);
  if (!user) throw redirect("/login");
  if (!user.FullAccess) throw redirect("/setup-2fa");
  return user;
}
