import {
  Alert,
  Badge,
  Button,
  Card,
  Checkbox,
  Group,
  Stack,
  Table,
  Text,
  Title,
} from "@mantine/core";
import {
  data,
  Form,
  redirect,
  useActionData,
  useLoaderData,
  useNavigation,
} from "react-router";

import { apiContext, problemMessage } from "~/api/api.server";
import {
  getSettingsSecurity,
  getSettingsSecurityHistory,
  putSettingsSecurity,
  type SecuritySettingChangeResponse,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { TwoFactorBanner } from "~/auth/TwoFactorBanner";
import { formatDateTime } from "~/lib/dates";
import { formText } from "~/lib/form";

import type { Route } from "./+types/settings-security";

export function meta() {
  return [{ title: "Безопасность — DevPlan" }];
}

export const TWO_FACTOR_LABEL =
  "Второй фактор при входе (код из приложения на телефоне)";

export async function loader({ context }: Route.LoaderArgs) {
  const me = await requireUser(context);
  if (me.Role !== "Admin") throw redirect("/");
  const client = context.get(apiContext);
  const [settings, history] = await Promise.all([
    getSettingsSecurity({ client }),
    getSettingsSecurityHistory({ client }),
  ]);
  if (!settings.data || !history.data)
    throw new Response("Не удалось загрузить настройки безопасности.", {
      status: 502,
    });
  return { settings: settings.data, history: history.data };
}

type ActionResult = { ok?: string; error?: string };

export async function action({ request, context }: Route.ActionArgs) {
  const form = await request.formData();
  const intent = formText(form, "intent");
  if (intent !== "on" && intent !== "off")
    return data<ActionResult>(
      { error: "Неизвестное действие." },
      { status: 400 },
    );
  const turnOn = intent === "on";
  // Выключение — только с подтверждением (без JS — обязательная отметка в форме, проверка и здесь).
  if (!turnOn && formText(form, "confirm") !== "on")
    return data<ActionResult>(
      { error: "Подтвердите выключение: вход будет только по паролю." },
      { status: 400 },
    );

  const {
    data: saved,
    error,
    response,
  } = await putSettingsSecurity({
    client: context.get(apiContext),
    body: { TwoFactorRequired: turnOn },
  });
  if (!saved)
    return data<ActionResult>(
      { error: problemMessage(error, "Не удалось сохранить настройку.") },
      { status: response?.status ?? 502 },
    );
  return data<ActionResult>({
    ok: saved.TwoFactorRequired
      ? "Второй фактор включён: при входе снова нужен код из приложения."
      : "Второй фактор выключен: вход только по логину и паролю.",
  });
}

/**
 * «Настройки → Безопасность»: второй фактор при входе на всю систему — по умолчанию выключен,
 * администратор может включить его для всех. Внизу — последние изменения.
 */
export default function SettingsSecurity() {
  const { settings, history } = useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const busy = navigation.state === "submitting";
  const on = settings.TwoFactorRequired;

  return (
    <Stack maw={760}>
      <Title order={1}>Безопасность</Title>
      {on ? null : (
        <TwoFactorBanner
          development={settings.DevelopmentEnvironment}
          showLink={false}
        />
      )}
      {result?.error ? (
        <Alert color="red" role="alert">
          {result.error}
        </Alert>
      ) : null}
      {result?.ok ? (
        <Alert color="green" role="status">
          {result.ok}
        </Alert>
      ) : null}

      <Card withBorder padding="lg">
        <Stack>
          <Group justify="space-between" wrap="nowrap">
            <Title order={3}>{TWO_FACTOR_LABEL}</Title>
            <Badge color={on ? "green" : "red"} variant="light">
              {on ? "включён" : "выключен"}
            </Badge>
          </Group>
          {on ? (
            <Form method="post">
              <input type="hidden" name="intent" value="off" />
              <Stack>
                <Text size="sm">
                  Сейчас для входа нужен пароль и код из приложения. Выключение
                  действует на всех пользователей: вход станет только по логину
                  и паролю. Подключённые приложения и коды восстановления
                  сохранятся.
                </Text>
                <Checkbox
                  name="confirm"
                  required
                  label="Понимаю: вход будет только по паролю. Не выключайте в рабочей системе."
                />
                <Button
                  type="submit"
                  color="red"
                  variant="outline"
                  loading={busy}
                  w="fit-content"
                >
                  Выключить второй фактор
                </Button>
              </Stack>
            </Form>
          ) : (
            <Form method="post">
              <input type="hidden" name="intent" value="on" />
              <Stack>
                <Text size="sm">
                  Сейчас вход только по логину и паролю
                  {settings.DevelopmentEnvironment
                    ? "."
                    : " — а это рабочая система."}{" "}
                  После включения все, кто вошёл без кода, должны будут войти
                  заново с кодом или подключить приложение (и вы тоже, если
                  вошли без кода).
                </Text>
                <Button type="submit" loading={busy} w="fit-content">
                  Включить второй фактор
                </Button>
              </Stack>
            </Form>
          )}
        </Stack>
      </Card>

      <section aria-label="История изменений">
        <Stack gap="xs">
          <Title order={3}>История изменений</Title>
          <HistoryTable history={history} />
        </Stack>
      </section>
    </Stack>
  );
}

function HistoryTable({
  history,
}: {
  history: SecuritySettingChangeResponse[];
}) {
  if (history.length === 0)
    return (
      <Text c="dimmed" size="sm">
        Изменений не было: действует значение по умолчанию — второй фактор
        выключен.
      </Text>
    );
  return (
    <Table striped>
      <Table.Thead>
        <Table.Tr>
          <Table.Th>Когда</Table.Th>
          <Table.Th>Кто</Table.Th>
          <Table.Th>Было → стало</Table.Th>
        </Table.Tr>
      </Table.Thead>
      <Table.Tbody>
        {history.map((change) => (
          <Table.Tr key={change.ChangedAt}>
            <Table.Td>{formatDateTime(change.ChangedAt)}</Table.Td>
            <Table.Td>
              {change.Source === "Console"
                ? "консольная команда"
                : (change.ChangedByName ?? "—")}
            </Table.Td>
            <Table.Td>
              {stateLabel(change.FromValue)} → {stateLabel(change.ToValue)}
            </Table.Td>
          </Table.Tr>
        ))}
      </Table.Tbody>
    </Table>
  );
}

function stateLabel(on: boolean): string {
  return on ? "включён" : "выключен";
}
