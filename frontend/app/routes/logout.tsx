import { redirect } from "react-router";

import { apiContext } from "~/api/api.server";
import { postAuthLogout } from "~/api/generated";

import type { Route } from "./+types/logout";

/** Выход: API удаляет cookie и отзывает все сессии пользователя; дальше — экран входа. */
export async function action({ context }: Route.ActionArgs) {
  await postAuthLogout({ client: context.get(apiContext) });
  return redirect("/login");
}

export function loader() {
  return redirect("/");
}
