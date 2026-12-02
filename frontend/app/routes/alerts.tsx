import {
  Alert,
  Badge,
  Button,
  Card,
  Group,
  NativeSelect,
  SimpleGrid,
  Stack,
  Table,
  Text,
  Title,
} from "@mantine/core";
import {
  data,
  Form,
  Link,
  useActionData,
  useLoaderData,
  useNavigation,
} from "react-router";

import { apiContext, problemMessage } from "~/api/api.server";
import {
  type AlertStatus,
  type AlertType,
  getAlerts,
  postAlertsByIdAcknowledge,
  postAlertsByIdResolve,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDateTime } from "~/lib/dates";
import { formText } from "~/lib/form";
import {
  ALERT_SEVERITY_COLORS,
  ALERT_SEVERITY_LABELS,
  ALERT_STATUS_COLORS,
  ALERT_STATUS_LABELS,
  ALERT_TYPE_LABELS,
  canViewPlanFact,
} from "~/lib/metrics";

import type { Route } from "./+types/alerts";

export function meta() {
  return [{ title: "Алерты — DevPlan" }];
}

const STATUSES = Object.keys(ALERT_STATUS_LABELS) as AlertStatus[];
const TYPES = Object.keys(ALERT_TYPE_LABELS) as AlertType[];

export async function loader({ request, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  if (!canViewPlanFact(user.Role))
    throw new Response(
      "Алерты доступны тимлиду, руководителю и администратору.",
      { status: 403 },
    );

  const url = new URL(request.url);
  const status = STATUSES.find(
    (value) => value === url.searchParams.get("status"),
  );
  const type = TYPES.find((value) => value === url.searchParams.get("type"));
  const { data: alerts, response } = await getAlerts({
    client: context.get(apiContext),
    query: { status, type, take: 200 },
  });
  if (!alerts)
    throw new Response("Не удалось загрузить алерты.", {
      status: response?.status ?? 502,
    });

  return {
    user,
    alerts,
    status: status ?? "",
    type: type ?? "",
  };
}

type ActionResult = { ok?: string; error?: string };

export async function action({ request, context }: Route.ActionArgs) {
  const user = await requireUser(context);
  if (!canViewPlanFact(user.Role))
    return data<ActionResult>(
      { error: "Недостаточно прав для действия с алертом." },
      { status: 403 },
    );

  const form = await request.formData();
  const intent = formText(form, "intent");
  const id = formText(form, "id");
  if (!id)
    return data<ActionResult>({ error: "Не указан алерт." }, { status: 400 });

  const client = context.get(apiContext);
  const result =
    intent === "acknowledge"
      ? await postAlertsByIdAcknowledge({ client, path: { id } })
      : intent === "resolve"
        ? await postAlertsByIdResolve({ client, path: { id } })
        : null;
  if (!result)
    return data<ActionResult>(
      { error: "Неизвестное действие." },
      { status: 400 },
    );
  if (!result.data)
    return data<ActionResult>(
      {
        error: problemMessage(
          result.error,
          intent === "acknowledge"
            ? "Не удалось подтвердить алерт."
            : "Не удалось закрыть алерт.",
        ),
      },
      { status: result.response?.status ?? 502 },
    );

  return data<ActionResult>({
    ok:
      intent === "acknowledge"
        ? "Алерт подтверждён."
        : "Алерт закрыт. Если условие сохранится, следующий расчёт создаст новый.",
  });
}

export default function Alerts() {
  const { alerts, status, type } = useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const busy = navigation.state === "submitting";

  return (
    <Stack>
      <div>
        <Title order={1}>Алерты</Title>
        <Text c="dimmed" mt={4}>
          Риск, просрочка, простой стадии, агент офлайн и всплеск токенов.
          Условие пересчитывается фоновой задачей; исчезнувшая причина закрывает
          алерт автоматически.
        </Text>
      </div>

      <SimpleGrid cols={{ base: 2, sm: 4 }}>
        <Fact label="Открыто" value={alerts.Open} tone="red" />
        <Fact label="Подтверждено" value={alerts.Acknowledged} tone="orange" />
        <Fact label="Закрыто" value={alerts.Resolved} tone="gray" />
        <Fact label="В выборке" value={alerts.Items.length} />
      </SimpleGrid>

      <Card withBorder padding="md">
        <Form method="get">
          <Group align="end" gap="sm" wrap="wrap">
            <NativeSelect
              name="status"
              label="Статус"
              defaultValue={status}
              data={[
                { value: "", label: "Все статусы" },
                ...STATUSES.map((value) => ({
                  value,
                  label: ALERT_STATUS_LABELS[value],
                })),
              ]}
            />
            <NativeSelect
              name="type"
              label="Тип"
              defaultValue={type}
              data={[
                { value: "", label: "Все типы" },
                ...TYPES.map((value) => ({
                  value,
                  label: ALERT_TYPE_LABELS[value],
                })),
              ]}
            />
            <Button type="submit">Показать</Button>
            {status || type ? (
              <Button component={Link} to="/alerts" variant="subtle">
                Сбросить
              </Button>
            ) : null}
          </Group>
        </Form>
      </Card>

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

      {alerts.Items.length === 0 ? (
        <Card withBorder padding="lg">
          <Text c="dimmed">
            Алертов нет. Это нормально: условия появятся при риске, просрочке,
            простое, офлайне агента или всплеске токенов.
          </Text>
        </Card>
      ) : (
        <Table.ScrollContainer minWidth={1040}>
          <Table striped highlightOnHover verticalSpacing="sm">
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Когда</Table.Th>
                <Table.Th>Тип</Table.Th>
                <Table.Th>Важность</Table.Th>
                <Table.Th>Ссылка</Table.Th>
                <Table.Th>Сообщение</Table.Th>
                <Table.Th>Статус</Table.Th>
                <Table.Th>Действия</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {alerts.Items.map((item) => (
                <Table.Tr key={item.Id}>
                  <Table.Td>{formatDateTime(item.CreatedAt)}</Table.Td>
                  <Table.Td>{ALERT_TYPE_LABELS[item.Type]}</Table.Td>
                  <Table.Td>
                    <Badge
                      color={ALERT_SEVERITY_COLORS[item.Severity]}
                      variant="light"
                    >
                      {ALERT_SEVERITY_LABELS[item.Severity]}
                    </Badge>
                  </Table.Td>
                  <Table.Td>
                    {item.Link ? (
                      <Link to={item.Link}>
                        {item.EntityType === "Stage" ? "Стадия" : "Агент"}
                      </Link>
                    ) : (
                      "—"
                    )}
                  </Table.Td>
                  <Table.Td>
                    <Text size="sm">{item.Message}</Text>
                  </Table.Td>
                  <Table.Td>
                    <Stack gap={2}>
                      <Badge
                        color={ALERT_STATUS_COLORS[item.Status]}
                        variant="light"
                      >
                        {ALERT_STATUS_LABELS[item.Status]}
                      </Badge>
                      {item.AcknowledgedByName ? (
                        <Text size="xs" c="dimmed">
                          подтвердил {item.AcknowledgedByName}
                        </Text>
                      ) : null}
                      {item.ResolvedAt ? (
                        <Text size="xs" c="dimmed">
                          закрыт {formatDateTime(item.ResolvedAt)}
                          {item.ResolvedByName
                            ? `, ${item.ResolvedByName}`
                            : ", автоматически"}
                        </Text>
                      ) : null}
                    </Stack>
                  </Table.Td>
                  <Table.Td>
                    <Group gap="xs">
                      {item.Status === "Open" ? (
                        <Form method="post">
                          <input
                            type="hidden"
                            name="intent"
                            value="acknowledge"
                          />
                          <input type="hidden" name="id" value={item.Id} />
                          <Button
                            type="submit"
                            size="xs"
                            variant="light"
                            loading={busy}
                          >
                            Подтвердить
                          </Button>
                        </Form>
                      ) : null}
                      {item.Status !== "Resolved" ? (
                        <Form method="post">
                          <input type="hidden" name="intent" value="resolve" />
                          <input type="hidden" name="id" value={item.Id} />
                          <Button
                            type="submit"
                            size="xs"
                            color="gray"
                            variant="light"
                            loading={busy}
                          >
                            Закрыть
                          </Button>
                        </Form>
                      ) : null}
                    </Group>
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      )}

      <Text size="xs" c="dimmed">
        Подтверждённый алерт остаётся в списке, пока условие не исчезнет.
        Закрытый вручную алерт не подавляется: если причина сохранится,
        следующий пересчёт создаст новый.
      </Text>
    </Stack>
  );
}

function Fact({
  label,
  value,
  tone,
}: {
  label: string;
  value: number;
  tone?: string;
}) {
  return (
    <Card withBorder padding="sm">
      <Text size="xs" c="dimmed" tt="uppercase">
        {label}
      </Text>
      <Text fw={700} fz={24} c={tone}>
        {value}
      </Text>
    </Card>
  );
}
