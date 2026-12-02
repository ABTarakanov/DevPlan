import type { LoaderFunctionArgs } from "react-router";

import { apiBaseUrl, forwardedCookieHeader } from "~/api/api.server";

const KINDS = new Set(["Project", "Employee"]);
const FORMATS = new Set(["Csv", "Xlsx"]);

/**
 * BFF-экспорт отчёта: браузер не ходит в API напрямую. Cookie сессии API
 * пробрасывается как есть, поток и заголовки файла возвращаются без изменений.
 */
export async function loader({ request }: LoaderFunctionArgs) {
  const url = new URL(request.url);
  const kind = url.searchParams.get("kind") ?? "Project";
  const format = url.searchParams.get("format") ?? "Csv";
  if (!KINDS.has(kind) || !FORMATS.has(format))
    return new Response("Неверный формат экспорта.", { status: 400 });

  const forward = new URLSearchParams({ kind, format });
  for (const name of ["projectId", "userId", "from", "to", "includeClosed"]) {
    const value = url.searchParams.get(name);
    if (value) forward.set(name, value);
  }

  const headers = new Headers();
  const cookie = forwardedCookieHeader(request.headers.get("cookie"));
  if (cookie) headers.set("Cookie", cookie);

  const upstream = await fetch(
    `${apiBaseUrl()}/api/v1/reports/export?${forward.toString()}`,
    { headers, redirect: "manual" },
  );

  if (!upstream.ok) {
    const problem = await upstream.text();
    return new Response(problem, {
      status: upstream.status,
      headers: {
        "Content-Type":
          upstream.headers.get("Content-Type") ?? "application/problem+json",
      },
    });
  }

  const responseHeaders = new Headers();
  for (const name of [
    "Content-Type",
    "Content-Disposition",
    "Content-Length",
    "Cache-Control",
  ]) {
    const value = upstream.headers.get(name);
    if (value) responseHeaders.set(name, value);
  }
  if (!responseHeaders.has("Content-Disposition")) {
    const extension = format === "Xlsx" ? "xlsx" : "csv";
    responseHeaders.set(
      "Content-Disposition",
      `attachment; filename="report.${extension}"`,
    );
  }

  return new Response(upstream.body, {
    status: upstream.status,
    headers: responseHeaders,
  });
}
