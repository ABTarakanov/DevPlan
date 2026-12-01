import {
  Alert,
  Badge,
  Button,
  Card,
  Code,
  Group,
  NativeSelect,
  Stack,
  Table,
  Text,
  Title,
} from "@mantine/core";
import {
  data,
  Form,
  useActionData,
  useLoaderData,
  useNavigation,
} from "react-router";

import { apiContext, problemMessage } from "~/api/api.server";
import {
  type AgentListItem,
  getAgents,
  getUsers,
  postAgentsByIdRevoke,
  postAgentsEnrollmentCodes,
  type UserListItem,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDateTime } from "~/lib/dates";
import { formText } from "~/lib/form";

import type { Route } from "./+types/agents";

export function meta() {
  return [{ title: "Агенты — DevPlan" }];
}

export async function loader({ context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  const { data: agents, response } = await getAgents({
    client: context.get(apiContext),
  });
  if (!agents)
    throw new Response("Не удалось загрузить агентов.", {
      status: response?.status ?? 502,
    });
  let users: UserListItem[] = [];
  if (user.Role === "Admin") {
    const { data: allUsers, response: usersResponse } = await getUsers({
      client: context.get(apiContext),
    });
    if (!allUsers)
      throw new Response("Не удалось загрузить пользователей.", {
        status: usersResponse?.status ?? 502,
      });
    users = allUsers;
  }

  return { user, agents, users };
}

type ActionResult = {
  ok?: string;
  error?: string;
  code?: string;
  expiresAt?: string;
};

export async function action({ request, context }: Route.ActionArgs) {
  const form = await request.formData();
  const intent = formText(form, "intent");
  if (intent !== "code" && intent !== "revoke")
    return data<ActionResult>(
      { error: "Неизвестное действие." },
      { status: 400 },
    );

  if (intent === "code") {
    const client = context.get(apiContext);
    const userId = formText(form, "userId");
    const {
      data: created,
      error,
      response,
    } = await postAgentsEnrollmentCodes({
      client,
      body: userId ? { user_id: userId } : {},
    });
    if (!created)
      return data<ActionResult>(
        { error: problemMessage(error, "Не удалось создать код.") },
        { status: response?.status ?? 502 },
      );
    return data<ActionResult>({
      ok: "Код создан. Он действует 15 минут и используется один раз.",
      code: created.code,
      expiresAt: created.expires_at,
    });
  }

  const id = formText(form, "id");
  if (!id)
    return data<ActionResult>({ error: "Не указан агент." }, { status: 400 });
  const client = context.get(apiContext);
  const { error, response } = await postAgentsByIdRevoke({
    client,
    path: { id },
  });
  if (!response?.ok)
    return data<ActionResult>(
      { error: problemMessage(error, "Не удалось отозвать агента.") },
      { status: response?.status ?? 502 },
    );
  return data<ActionResult>({
    ok: "Агент отозван: его токен больше не действует.",
  });
}

const STATUS_LABELS: Record<string, string> = {
  online: "онлайн",
  idle: "простаивает",
  offline: "офлайн",
  revoked: "отозван",
};

const STATUS_COLORS: Record<string, string> = {
  online: "green",
  idle: "yellow",
  offline: "gray",
  revoked: "red",
};

/** Устройства сбора: список агентов, одноразовые коды и отзыв. */
export default function Agents() {
  const { user, agents, users } = useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const busy = navigation.state === "submitting";

  return (
    <Stack>
      <div>
        <Title order={1}>Агенты</Title>
        <Text c="dimmed" mt={4}>
          Устройства, которые присылают сессии Claude Code и OpenCode, токены и
          коммиты. Токен показывается только префиксом; полный код регистрации
          выдаётся один раз.
        </Text>
      </div>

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
          <Title order={3}>Подключить устройство</Title>
          <Text size="sm">
            Получите одноразовый код и выполните на компьютере разработчика:{" "}
            <Code>
              dotnet run --project agent/src/DevPlan.Agent -- enroll --code
              &lt;код&gt;
            </Code>
            .
          </Text>
          <Form method="post">
            <input type="hidden" name="intent" value="code" />
            <Group align="end">
              {user.Role === "Admin" ? (
                <NativeSelect
                  name="userId"
                  label="Для пользователя"
                  description="Пусто — для себя"
                  data={[
                    { value: "", label: "— я —" },
                    ...users.map((item) => ({
                      value: item.Id,
                      label: `${item.DisplayName} (${item.UserName})`,
                    })),
                  ]}
                />
              ) : null}
              <Button type="submit" loading={busy}>
                Получить код
              </Button>
            </Group>
          </Form>
          {result?.code ? (
            <Alert color="blue" title="Код регистрации" role="status">
              <Stack gap={4}>
                <Code fz="md">{result.code}</Code>
                {result.expiresAt ? (
                  <Text size="sm">
                    Действует до {formatDateTime(result.expiresAt)}.
                  </Text>
                ) : null}
              </Stack>
            </Alert>
          ) : null}
        </Stack>
      </Card>

      {agents.length === 0 ? (
        <Card withBorder padding="lg">
          <Text c="dimmed">
            Агентов пока нет. Получите код и подключите устройство.
          </Text>
        </Card>
      ) : (
        <Table striped highlightOnHover>
          <Table.Thead>
            <Table.Tr>
              {user.Role === "Admin" ? <Table.Th>Пользователь</Table.Th> : null}
              <Table.Th>Устройство</Table.Th>
              <Table.Th>ОС и версия</Table.Th>
              <Table.Th>Статус</Table.Th>
              <Table.Th>Последняя связь</Table.Th>
              <Table.Th>Токен</Table.Th>
              {user.Role === "Admin" ? <Table.Th /> : null}
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {agents.map((agent) => (
              <AgentRow
                key={agent.id}
                agent={agent}
                showUser={user.Role === "Admin"}
                busy={busy}
              />
            ))}
          </Table.Tbody>
        </Table>
      )}
    </Stack>
  );
}

function AgentRow({
  agent,
  showUser,
  busy,
}: {
  agent: AgentListItem;
  showUser: boolean;
  busy: boolean;
}) {
  return (
    <Table.Tr>
      {showUser ? (
        <Table.Td>
          {agent.display_name || agent.user_name}
          <Text size="xs" c="dimmed">
            {agent.user_name}
          </Text>
        </Table.Td>
      ) : null}
      <Table.Td>
        {agent.machine_name}
        <Text size="xs" c="dimmed" ff="monospace">
          {agent.machine_id}
        </Text>
      </Table.Td>
      <Table.Td>
        {agent.os}
        <Text size="xs" c="dimmed">
          агент {agent.version}
        </Text>
      </Table.Td>
      <Table.Td>
        <Badge color={STATUS_COLORS[agent.status] ?? "gray"} variant="light">
          {STATUS_LABELS[agent.status] ?? agent.status}
        </Badge>
      </Table.Td>
      <Table.Td>
        {agent.last_seen_at ? formatDateTime(agent.last_seen_at) : "—"}
      </Table.Td>
      <Table.Td>
        <Code>{agent.token_prefix ?? "—"}</Code>
      </Table.Td>
      {showUser ? (
        <Table.Td>
          {agent.status !== "revoked" ? (
            <Form method="post">
              <input type="hidden" name="intent" value="revoke" />
              <input type="hidden" name="id" value={agent.id} />
              <Button
                type="submit"
                color="red"
                variant="subtle"
                size="xs"
                loading={busy}
              >
                Отозвать
              </Button>
            </Form>
          ) : null}
        </Table.Td>
      ) : null}
    </Table.Tr>
  );
}
