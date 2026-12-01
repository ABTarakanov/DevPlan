import {
  AppShell,
  Button,
  Group,
  NavLink,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import {
  Form,
  NavLink as RouterNavLink,
  Outlet,
  useLoaderData,
} from "react-router";

import { apiContext } from "~/api/api.server";
import { getSettingsSecurity } from "~/api/generated";
import { menuItems, ROLE_LABELS } from "~/auth/menu";
import { requireUser } from "~/auth/session.server";
import { TwoFactorBanner } from "~/auth/TwoFactorBanner";

import type { Route } from "./+types/app-layout";

export async function loader({ context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  // Второй фактор выключен — предупреждение только администратору; цвет — по окружению API.
  if (user.Role !== "Admin" || user.TwoFactorRequired)
    return { user, twoFactorOff: null };
  const { data: settings } = await getSettingsSecurity({
    client: context.get(apiContext),
  });
  return {
    user,
    twoFactorOff:
      settings && !settings.TwoFactorRequired
        ? { development: settings.DevelopmentEnvironment }
        : null,
  };
}

/** Оболочка экранов после входа: шапка с пользователем и выходом, меню по роли. */
export default function AppLayout() {
  const { user, twoFactorOff } = useLoaderData<typeof loader>();

  return (
    <AppShell
      header={{ height: 56 }}
      navbar={{ width: 220, breakpoint: "sm" }}
      padding="md"
    >
      <AppShell.Header>
        <Group h="100%" px="md" justify="space-between">
          <Title order={3}>DevPlan</Title>
          <Group gap="sm">
            <Text size="sm">
              {user.DisplayName || user.UserName} · {ROLE_LABELS[user.Role]}
            </Text>
            <Form method="post" action="/logout">
              <Button type="submit" variant="default" size="xs">
                Выйти
              </Button>
            </Form>
          </Group>
        </Group>
      </AppShell.Header>
      <AppShell.Navbar p="xs">
        <Stack gap={2} component="nav" aria-label="Меню">
          {menuItems(user.Role).map((item) => (
            <NavLink
              key={item.to}
              component={RouterNavLink}
              to={item.to}
              end={item.to === "/"}
              label={item.label}
            />
          ))}
        </Stack>
      </AppShell.Navbar>
      <AppShell.Main>
        {twoFactorOff ? (
          <TwoFactorBanner development={twoFactorOff.development} />
        ) : null}
        <Outlet context={user} />
      </AppShell.Main>
    </AppShell>
  );
}
