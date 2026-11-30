import {
  Alert,
  Badge,
  Button,
  Card,
  Group,
  NativeSelect,
  PasswordInput,
  SimpleGrid,
  Stack,
  Table,
  Text,
  TextInput,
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
  getUsers,
  postUsers,
  postUsersByIdBlock,
  postUsersByIdResetTwoFactor,
  postUsersByIdUnblock,
  type UserListItem,
  type UserRole,
} from "~/api/generated";
import { ROLE_LABELS } from "~/auth/menu";
import { requireUser } from "~/auth/session.server";
import { formatDateTime } from "~/lib/dates";
import { formText } from "~/lib/form";

import type { Route } from "./+types/users";

export function meta() {
  return [{ title: "Пользователи — DevPlan" }];
}

export async function loader({ context }: Route.LoaderArgs) {
  const me = await requireUser(context);
  if (me.Role !== "Admin")
    throw new Response("Раздел доступен только администратору.", {
      status: 403,
    });

  const { data: users, response } = await getUsers({
    client: context.get(apiContext),
  });
  if (!users)
    throw new Response("Не удалось загрузить пользователей.", {
      status: response?.status ?? 502,
    });
  return { users, meId: me.Id };
}

type ActionResult = { ok?: string; error?: string };

export async function action({ request, context }: Route.ActionArgs) {
  const form = await request.formData();
  const client = context.get(apiContext);
  const intent = formText(form, "intent");
  const id = formText(form, "id");

  if (intent === "create") {
    const role = formText(form, "role");
    if (!ROLE_OPTIONS.some((option) => option.value === role))
      return data<ActionResult>(
        { error: "Недопустимая роль." },
        { status: 400 },
      );

    const {
      data: created,
      error,
      response,
    } = await postUsers({
      client,
      body: {
        UserName: formText(form, "userName").trim(),
        DisplayName: formText(form, "displayName").trim(),
        Role: role as UserRole,
        Password: formText(form, "password"),
      },
    });
    if (!created)
      return failure(
        error,
        response?.status,
        "Не удалось создать пользователя.",
      );
    return data<ActionResult>({
      ok: `Пользователь «${created.UserName}» создан. Передайте ему логин и начальный пароль.`,
    });
  }

  const path = { id };
  const call =
    intent === "block"
      ? postUsersByIdBlock({ client, path })
      : intent === "unblock"
        ? postUsersByIdUnblock({ client, path })
        : intent === "reset-2fa"
          ? postUsersByIdResetTwoFactor({ client, path })
          : null;
  if (!call)
    return data<ActionResult>(
      { error: "Неизвестное действие." },
      { status: 400 },
    );

  const { error, response } = await call;
  if (!response?.ok)
    return failure(error, response?.status, "Не удалось выполнить действие.");
  const messages: Record<string, string> = {
    block: "Пользователь заблокирован, его сессии закрыты.",
    unblock: "Пользователь разблокирован.",
    "reset-2fa":
      "Второй фактор сброшен: при следующем входе пользователь подключит приложение заново.",
  };
  return data<ActionResult>({ ok: messages[intent] });
}

function failure(error: unknown, status: number | undefined, fallback: string) {
  return data<ActionResult>(
    { error: problemMessage(error, fallback) },
    { status: status ?? 502 },
  );
}

function confirmSubmit(message: string) {
  return (event: { preventDefault(): void }) => {
    if (!window.confirm(message)) event.preventDefault();
  };
}

function UserState({ user }: { user: UserListItem }) {
  if (user.IsBlocked) return <Badge color="red">Заблокирован</Badge>;
  if (user.LockedOutUntil)
    return (
      <Badge color="orange">
        Вход приостановлен до {formatDateTime(user.LockedOutUntil)}
      </Badge>
    );
  return <Badge color="green">Активен</Badge>;
}

function UserActions({ user, isMe }: { user: UserListItem; isMe: boolean }) {
  const name = user.DisplayName || user.UserName;
  return (
    <Group gap="xs" wrap="nowrap">
      {isMe ? (
        <Text size="sm" c="dimmed">
          это вы
        </Text>
      ) : (
        <Form
          method="post"
          onSubmit={
            user.IsBlocked
              ? undefined
              : confirmSubmit(
                  `Заблокировать «${name}»? Его сессии закроются сразу.`,
                )
          }
        >
          <input type="hidden" name="id" value={user.Id} />
          <input
            type="hidden"
            name="intent"
            value={user.IsBlocked ? "unblock" : "block"}
          />
          <Button type="submit" size="xs" variant="default">
            {user.IsBlocked ? "Разблокировать" : "Заблокировать"}
          </Button>
        </Form>
      )}
      {user.TwoFactorEnabled ? (
        <Form
          method="post"
          onSubmit={confirmSubmit(
            `Сбросить второй фактор «${name}»? ${isMe ? "Вы" : "Пользователь"} выйдете из системы и подключите приложение заново.`,
          )}
        >
          <input type="hidden" name="id" value={user.Id} />
          <input type="hidden" name="intent" value="reset-2fa" />
          <Button type="submit" size="xs" variant="default">
            Сбросить второй фактор
          </Button>
        </Form>
      ) : null}
    </Group>
  );
}

const ROLE_OPTIONS: { value: UserRole; label: string }[] = [
  { value: "Admin", label: ROLE_LABELS.Admin },
  { value: "Manager", label: ROLE_LABELS.Manager },
  { value: "TechLead", label: ROLE_LABELS.TechLead },
  { value: "Developer", label: ROLE_LABELS.Developer },
  { value: "Viewer", label: ROLE_LABELS.Viewer },
];

/** «Пользователи» — только администратор (API отвечает 403 остальным; пункт меню скрыт). */
export default function Users() {
  const { users, meId } = useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();

  return (
    <Stack>
      <Title order={1}>Пользователи</Title>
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

      <Table.ScrollContainer minWidth={760}>
        <Table striped verticalSpacing="xs">
          <Table.Thead>
            <Table.Tr>
              <Table.Th>Логин</Table.Th>
              <Table.Th>Имя</Table.Th>
              <Table.Th>Роль</Table.Th>
              <Table.Th>Второй фактор</Table.Th>
              <Table.Th>Состояние</Table.Th>
              <Table.Th>Действия</Table.Th>
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {users.map((user) => (
              <Table.Tr key={user.Id}>
                <Table.Td>{user.UserName}</Table.Td>
                <Table.Td>{user.DisplayName}</Table.Td>
                <Table.Td>{ROLE_LABELS[user.Role]}</Table.Td>
                <Table.Td>
                  {user.TwoFactorEnabled ? "подключён" : "не подключён"}
                </Table.Td>
                <Table.Td>
                  <UserState user={user} />
                </Table.Td>
                <Table.Td>
                  <UserActions user={user} isMe={user.Id === meId} />
                </Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      </Table.ScrollContainer>

      <Card withBorder padding="lg" maw={640}>
        <Form method="post" key={result?.ok}>
          <input type="hidden" name="intent" value="create" />
          <Stack>
            <Title order={3}>Новый пользователь</Title>
            <SimpleGrid cols={{ base: 1, sm: 2 }}>
              <TextInput
                name="userName"
                label="Логин"
                description="Латиница, цифры, точка, дефис, подчёркивание"
                autoComplete="off"
                required
              />
              <TextInput
                name="displayName"
                label="Имя"
                placeholder="Иванов И. И."
                required
              />
              <NativeSelect
                name="role"
                label="Роль"
                data={ROLE_OPTIONS}
                defaultValue="Developer"
              />
              <PasswordInput
                name="password"
                label="Начальный пароль"
                description="Не короче 12 символов"
                autoComplete="new-password"
                required
              />
            </SimpleGrid>
            <Group>
              <Button type="submit" loading={navigation.state === "submitting"}>
                Создать
              </Button>
            </Group>
          </Stack>
        </Form>
      </Card>
    </Stack>
  );
}
