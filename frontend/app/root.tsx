import "@mantine/core/styles.css";

import {
  Anchor,
  ColorSchemeScript,
  Container,
  mantineHtmlProps,
  MantineProvider,
  Text,
  Title,
} from "@mantine/core";
import type { ReactNode } from "react";
import {
  isRouteErrorResponse,
  Links,
  Meta,
  Outlet,
  Scripts,
  ScrollRestoration,
} from "react-router";

import type { Route } from "./+types/root";
import { apiMiddleware } from "./api/api.server";

/** Каждый запрос к web: защита от чужих запросов, клиент API, cookie сессии — браузеру. */
export const middleware: Route.MiddlewareFunction[] = [apiMiddleware];

export function Layout({ children }: { children: ReactNode }) {
  return (
    <html lang="ru" {...mantineHtmlProps}>
      <head>
        <meta charSet="utf-8" />
        <meta name="viewport" content="width=device-width, initial-scale=1" />
        <ColorSchemeScript />
        <Meta />
        <Links />
      </head>
      <body>
        <MantineProvider>{children}</MantineProvider>
        <ScrollRestoration />
        <Scripts />
      </body>
    </html>
  );
}

export default function App() {
  return <Outlet />;
}

export function ErrorBoundary({ error }: Route.ErrorBoundaryProps) {
  const status = isRouteErrorResponse(error) ? error.status : 500;
  const [title, text] =
    status === 404
      ? ["Страница не найдена", "Проверьте адрес или вернитесь на главную."]
      : status === 403
        ? ["Нет доступа", "Раздел доступен другой роли."]
        : [
            "Ошибка",
            "Что-то пошло не так. Обновите страницу или повторите позже.",
          ];

  return (
    <Container size="sm" py="xl">
      <title>{`${title} — DevPlan`}</title>
      <Title order={1}>{title}</Title>
      <Text mt="md">{text}</Text>
      <Anchor href="/" mt="md" display="inline-block">
        На главную
      </Anchor>
    </Container>
  );
}
