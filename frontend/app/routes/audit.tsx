import {
  Alert,
  Badge,
  Button,
  Card,
  Group,
  NativeSelect,
  Pagination,
  SimpleGrid,
  Stack,
  Table,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import {
  Form,
  Link,
  useLoaderData,
  useNavigation,
  useSearchParams,
} from "react-router";

import { apiContext } from "~/api/api.server";
import {
  type AuditItem,
  getAudit,
  getAuditActions,
  getAuditEntityTypes,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDateTime } from "~/lib/dates";

import type { Route } from "./+types/audit";

export function meta() {
  return [{ title: "Аудит — DevPlan" }];
}

export async function loader({ request, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  if (user.Role !== "Admin")
    throw new Response("Аудит доступен только администратору.", {
      status: 403,
    });

  const url = new URL(request.url);
  const client = context.get(apiContext);
  const page = Math.max(1, Number(url.searchParams.get("page") ?? "1") || 1);
  const pageSize = 50;
  const query = {
    action: url.searchParams.get("action") || undefined,
    entityType: url.searchParams.get("entityType") || undefined,
    actorId: url.searchParams.get("actorId") || undefined,
    from: url.searchParams.get("from") || undefined,
    to: url.searchParams.get("to") || undefined,
    page,
    pageSize,
  };

  const [{ data: audit, response }, { data: actions }, { data: entityTypes }] =
    await Promise.all([
      getAudit({ client, query }),
      getAuditActions({ client }),
      getAuditEntityTypes({ client }),
    ]);
  if (!audit)
    throw new Response("Не удалось загрузить аудит.", {
      status: response?.status ?? 502,
    });

  return {
    audit,
    actions: actions ?? [],
    entityTypes: entityTypes ?? [],
    filters: {
      action: query.action ?? "",
      entityType: query.entityType ?? "",
      actorId: query.actorId ?? "",
      from: query.from ?? "",
      to: query.to ?? "",
    },
  };
}

function pageHref(searchParams: URLSearchParams, page: number): string {
  const next = new URLSearchParams(searchParams);
  next.set("page", String(page));
  return `?${next.toString()}`;
}

function ActionBadge({ action }: { action: string }) {
  const color = action.startsWith("report.")
    ? "blue"
    : action.startsWith("settings.")
      ? "orange"
      : action.startsWith("retention.")
        ? "grape"
        : "gray";
  return (
    <Badge color={color} variant="light" size="sm">
      {action}
    </Badge>
  );
}

function Details({ item }: { item: AuditItem }) {
  if (!item.Before && !item.After)
    return (
      <Text size="xs" c="dimmed">
        —
      </Text>
    );
  return (
    <details>
      <summary>
        <Text size="xs" c="dimmed" component="span">
          до / после
        </Text>
      </summary>
      <Stack gap={2} mt={4}>
        {item.Before ? (
          <Text size="xs" style={{ whiteSpace: "pre-wrap" }}>
            было: {item.Before}
          </Text>
        ) : null}
        {item.After ? (
          <Text size="xs" style={{ whiteSpace: "pre-wrap" }}>
            стало: {item.After}
          </Text>
        ) : null}
      </Stack>
    </details>
  );
}

/** Аудит: кто, что и когда изменил, включая доступ к персональным метрикам. */
export default function Audit() {
  const { audit, actions, entityTypes, filters } =
    useLoaderData<typeof loader>();
  const navigation = useNavigation();
  const [searchParams] = useSearchParams();
  const pages = Math.max(1, Math.ceil(audit.Total / (audit.PageSize || 50)));
  const busy = navigation.state === "loading";

  return (
    <Stack>
      <div>
        <Title order={1}>Аудит</Title>
        <Text c="dimmed" mt={4}>
          Значимые действия: изменения настроек, отчёты, доступ к персональным
          метрикам и очистка данных. Записи доступны только администратору.
        </Text>
      </div>

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 4 }}>
        <Card withBorder padding="md">
          <Text size="xs" c="dimmed" tt="uppercase">
            Всего записей
          </Text>
          <Text fz={26} fw={700}>
            {audit.Total}
          </Text>
        </Card>
        <Card withBorder padding="md">
          <Text size="xs" c="dimmed" tt="uppercase">
            Страница
          </Text>
          <Text fz={26} fw={700}>
            {audit.Page} / {pages}
          </Text>
        </Card>
        <Card withBorder padding="md">
          <Text size="xs" c="dimmed" tt="uppercase">
            Действий в фильтре
          </Text>
          <Text fz={26} fw={700}>
            {actions.length}
          </Text>
        </Card>
      </SimpleGrid>

      <Card withBorder padding="md">
        <Form method="get">
          <Group align="end" gap="sm" wrap="wrap">
            <NativeSelect
              label="Действие"
              name="action"
              defaultValue={filters.action}
              data={[
                { value: "", label: "Все действия" },
                ...actions.map((action) => ({ value: action, label: action })),
              ]}
            />
            <NativeSelect
              label="Сущность"
              name="entityType"
              defaultValue={filters.entityType}
              data={[
                { value: "", label: "Все сущности" },
                ...entityTypes.map((type) => ({ value: type, label: type })),
              ]}
            />
            <TextInput
              label="Автор"
              name="actorId"
              placeholder="GUID пользователя"
              defaultValue={filters.actorId}
            />
            <TextInput
              label="С"
              type="date"
              name="from"
              defaultValue={filters.from}
            />
            <TextInput
              label="По"
              type="date"
              name="to"
              defaultValue={filters.to}
            />
            <Button type="submit" loading={busy}>
              Показать
            </Button>
            <Button component={Link} to="/audit" variant="light">
              Сбросить
            </Button>
          </Group>
        </Form>
      </Card>

      {audit.Items.length === 0 ? (
        <Alert color="gray" title="Записей нет">
          За выбранными фильтрами аудит пуст.
        </Alert>
      ) : (
        <Table.ScrollContainer minWidth={1000}>
          <Table striped highlightOnHover verticalSpacing="sm">
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Время</Table.Th>
                <Table.Th>Автор</Table.Th>
                <Table.Th>Действие</Table.Th>
                <Table.Th>Сущность</Table.Th>
                <Table.Th>IP</Table.Th>
                <Table.Th>Детали</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {audit.Items.map((item) => (
                <Table.Tr key={item.Id}>
                  <Table.Td>{formatDateTime(item.CreatedAt)}</Table.Td>
                  <Table.Td>{item.ActorName ?? item.ActorId ?? "—"}</Table.Td>
                  <Table.Td>
                    <ActionBadge action={item.Action} />
                  </Table.Td>
                  <Table.Td>
                    <Text size="sm">{item.EntityType}</Text>
                    {item.EntityId ? (
                      <Text size="xs" c="dimmed">
                        {item.EntityId}
                      </Text>
                    ) : null}
                  </Table.Td>
                  <Table.Td>{item.Ip ?? "—"}</Table.Td>
                  <Table.Td>
                    <Details item={item} />
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      )}

      {pages > 1 ? (
        <Group justify="center">
          <Pagination
            total={pages}
            value={audit.Page}
            getItemProps={(page) => ({
              component: Link,
              to: pageHref(searchParams, page),
            })}
          />
        </Group>
      ) : null}
    </Stack>
  );
}
