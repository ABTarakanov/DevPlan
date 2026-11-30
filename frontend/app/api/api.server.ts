// BFF: браузер ходит только на web, web вызывает API со своей стороны.
// Cookie сессии API (`__Host-devplan_session`, `__Host-devplan_2fa`) web передаёт в API и возвращает браузеру как есть:
// HttpOnly — скрипты страницы её не видят, токенов в JS нет. Вызовы API — только на сервере (*.server.ts).

import { createContext, type MiddlewareFunction } from "react-router";

import { type Client, createClient, createConfig } from "./generated/client";

/** Cookie, которые принадлежат API; остальные cookie браузера в API не уходят. */
export const API_COOKIES = [
  "__Host-devplan_session",
  "__Host-devplan_2fa",
] as const;

/** Адрес API для web: в Docker Compose — `http://api:8080`, при `npm run dev` — API на компьютере. */
export function apiBaseUrl(): string {
  return process.env.API_BASE_URL ?? "http://127.0.0.1:5081";
}

/** Заголовок `Cookie` для API: только cookie API из запроса браузера. */
export function forwardedCookieHeader(
  cookieHeader: string | null,
): string | undefined {
  if (!cookieHeader) return undefined;
  const allowed = new Set<string>(API_COOKIES);
  const pairs = cookieHeader
    .split(";")
    .map((pair) => pair.trim())
    .filter((pair) => allowed.has(pair.slice(0, pair.indexOf("="))));
  return pairs.length > 0 ? pairs.join("; ") : undefined;
}

const SAFE_METHODS = new Set(["GET", "HEAD", "OPTIONS"]);

/** Запрос, меняющий данные, пришёл с чужого сайта. */
export function isCrossSiteRequest(request: Request): boolean {
  if (SAFE_METHODS.has(request.method.toUpperCase())) return false;

  const fetchSite = request.headers.get("sec-fetch-site");
  if (fetchSite !== null) return fetchSite !== "same-origin";

  const origin = request.headers.get("origin");
  if (origin === null) return false;
  try {
    return new URL(origin).origin !== new URL(request.url).origin;
  } catch {
    return true;
  }
}

/** Cookie API на время одного запроса браузера: `Set-Cookie` от API сразу меняют следующие вызовы. */
export class ApiCookieJar {
  private readonly cookies = new Map<string, string>();

  constructor(cookieHeader: string | null) {
    for (const pair of forwardedCookieHeader(cookieHeader)?.split("; ") ?? []) {
      const separator = pair.indexOf("=");
      this.cookies.set(pair.slice(0, separator), pair.slice(separator + 1));
    }
  }

  apply(setCookie: string): void {
    const [pair = "", ...attributes] = setCookie.split(";");
    const separator = pair.indexOf("=");
    if (separator <= 0) return;
    const name = pair.slice(0, separator).trim();
    if (!(API_COOKIES as readonly string[]).includes(name)) return;
    const value = pair.slice(separator + 1).trim();
    const expired = attributes.some((attribute) => {
      const [key = "", raw = ""] = attribute
        .split("=")
        .map((part) => part.trim());
      if (key.toLowerCase() === "max-age") return Number(raw) <= 0;
      if (key.toLowerCase() === "expires") return Date.parse(raw) <= Date.now();
      return false;
    });
    if (value === "" || expired) this.cookies.delete(name);
    else this.cookies.set(name, value);
  }

  header(): string | undefined {
    const pairs = [...this.cookies].map(([name, value]) => `${name}=${value}`);
    return pairs.length > 0 ? pairs.join("; ") : undefined;
  }
}

/** Клиент API на один запрос браузера: свои cookie и свой список `Set-Cookie` для ответа. */
export function createApiClient(
  request: Request,
  setCookies: string[],
): Client {
  const jar = new ApiCookieJar(request.headers.get("cookie"));
  const client = createClient(createConfig({ baseUrl: apiBaseUrl() }));
  client.interceptors.request.use((apiRequest) => {
    const cookie = jar.header();
    if (cookie) apiRequest.headers.set("Cookie", cookie);
    else apiRequest.headers.delete("Cookie");
    return apiRequest;
  });
  client.interceptors.response.use((response) => {
    for (const cookie of response.headers.getSetCookie()) {
      jar.apply(cookie);
      setCookies.push(cookie);
    }
    return response;
  });
  return client;
}

/** `Set-Cookie` от API — в ответ браузеру. */
export function withSetCookies(
  response: Response,
  setCookies: string[],
): Response {
  if (setCookies.length === 0) return response;
  try {
    for (const cookie of setCookies)
      response.headers.append("Set-Cookie", cookie);
    return response;
  } catch {
    const headers = new Headers(response.headers);
    for (const cookie of setCookies) headers.append("Set-Cookie", cookie);
    return new Response(response.body, {
      status: response.status,
      statusText: response.statusText,
      headers,
    });
  }
}

export const apiContext = createContext<Client>();

/** Middleware корня: защита от чужих запросов, клиент API в контексте, `Set-Cookie` API — браузеру. */
export const apiMiddleware: MiddlewareFunction<Response> = async (
  { request, context },
  next,
) => {
  if (isCrossSiteRequest(request)) {
    throw new Response("Запрос с другого сайта отклонён.", { status: 403 });
  }

  const setCookies: string[] = [];
  context.set(apiContext, createApiClient(request, setCookies));
  const response = await next();
  return withSetCookies(response, setCookies);
};

/** Ошибки API по полям (ValidationProblemDetails, `errors`): поле → первый текст. */
export function problemFieldErrors(
  error: unknown,
): Partial<Record<string, string>> {
  const result: Partial<Record<string, string>> = {};
  if (typeof error !== "object" || error === null) return result;
  const errors = (error as { errors?: unknown }).errors;
  if (typeof errors !== "object" || errors === null) return result;
  for (const [field, messages] of Object.entries(errors)) {
    if (Array.isArray(messages) && typeof messages[0] === "string")
      result[field] = messages[0];
  }
  return result;
}

/** Отказ API для формы: общий текст и ошибки у полей. */
export function formProblem(
  error: unknown,
  fallback: string,
): { error: string; errors: Partial<Record<string, string>> } {
  const errors = problemFieldErrors(error);
  const whole = errors[""];
  delete errors[""];
  return {
    error:
      Object.keys(errors).length > 0
        ? "Проверьте введённые данные."
        : (whole ?? problemMessage(error, fallback)),
    errors,
  };
}

/** Текст ошибки API для пользователя (ProblemDetails: `title`, затем `detail`). */
export function problemMessage(error: unknown, fallback: string): string {
  if (typeof error === "object" && error !== null) {
    const problem = error as {
      title?: unknown;
      detail?: unknown;
      errors?: unknown;
    };
    if (typeof problem.detail === "string" && problem.detail)
      return problem.detail;
    if (typeof problem.title === "string" && problem.title && !problem.errors)
      return problem.title;
  }
  return fallback;
}
