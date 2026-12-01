import {
  Alert,
  Badge,
  Button,
  Card,
  Code,
  Divider,
  Group,
  NativeSelect,
  SimpleGrid,
  Stack,
  Text,
  TextInput,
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
  getProjects,
  getStages,
  getUnmapped,
  postUnmappedCreateStage,
  postUnmappedIgnore,
  postUnmappedLink,
  type ProjectListItem,
  type StageListItem,
  type UnmappedItem,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDateTime, formatDuration, formatNumber } from "~/lib/dates";
import { formText, optionalText } from "~/lib/form";
import { canManageStages } from "~/lib/projects";

import type { Route } from "./+types/unmapped";

export function meta() {
  return [{ title: "Unmapped — DevPlan" }];
}

export async function loader({ context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  const client = context.get(apiContext);
  const { data: items, response } = await getUnmapped({ client });
  if (!items)
    throw new Response("Не удалось загрузить очередь unmapped.", {
      status: response?.status ?? 502,
    });

  let projects: ProjectListItem[] = [];
  let stages: StageListItem[] = [];
  if (canManageStages(user.Role)) {
    const [{ data: projectList }, { data: stageList }] = await Promise.all([
      getProjects({ client }),
      getStages({ client }),
    ]);
    projects = projectList ?? [];
    stages = stageList ?? [];
  }

  return { user, items, projects, stages };
}

type ActionResult = { ok?: string; error?: string };

export async function action({ request, context }: Route.ActionArgs) {
  const form = await request.formData();
  const intent = formText(form, "intent");
  const client = context.get(apiContext);
  const repositoryUrl = formText(form, "repositoryUrl");
  const branch = optionalText(form, "branch") ?? null;

  if (!repositoryUrl)
    return data<ActionResult>(
      { error: "Не указан репозиторий." },
      { status: 400 },
    );

  if (intent === "link") {
    const stageId = formText(form, "stageId");
    if (!stageId)
      return data<ActionResult>({ error: "Выберите стадию." }, { status: 400 });
    const { error, response } = await postUnmappedLink({
      client,
      body: { RepositoryUrl: repositoryUrl, Branch: branch, StageId: stageId },
    });
    if (!response?.ok)
      return failure(error, response?.status, "Не удалось привязать ветку.");
    return data<ActionResult>({ ok: "Ветка привязана, правило запомнено." });
  }

  if (intent === "create-stage") {
    const projectId = formText(form, "projectId");
    if (!projectId)
      return data<ActionResult>({ error: "Выберите проект." }, { status: 400 });
    const {
      data: stage,
      error,
      response,
    } = await postUnmappedCreateStage({
      client,
      body: {
        RepositoryUrl: repositoryUrl,
        Branch: branch,
        ProjectId: projectId,
        Key: optionalText(form, "key") ?? null,
        Title: optionalText(form, "title") ?? null,
      },
    });
    if (!stage)
      return failure(error, response?.status, "Не удалось создать стадию.");
    return data<ActionResult>({
      ok: `Стадия «${stage.Title}» создана и привязана.`,
    });
  }

  if (intent === "ignore") {
    const { error, response } = await postUnmappedIgnore({
      client,
      body: { RepositoryUrl: repositoryUrl, Branch: branch },
    });
    if (!response?.ok)
      return failure(error, response?.status, "Не удалось игнорировать ветку.");
    return data<ActionResult>({
      ok: "Ветка игнорируется и больше не попадёт в очередь.",
    });
  }

  return data<ActionResult>(
    { error: "Неизвестное действие." },
    { status: 400 },
  );
}

function failure(error: unknown, status: number | undefined, fallback: string) {
  return data<ActionResult>(
    { error: problemMessage(error, fallback) },
    { status: status ?? 502 },
  );
}

/** Активность, которую не удалось привязать к стадии: привязать, создать стадию или игнорировать. */
export default function Unmapped() {
  const { user, items, projects, stages } = useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const busy = navigation.state === "submitting";
  const canResolve = canManageStages(user.Role);

  const stageOptions = stages.map((stage) => ({
    value: stage.Id,
    label: `${stage.ProjectKey} · ${stage.Key} — ${stage.Title}`,
  }));
  const projectOptions = projects
    .filter((project) => project.Status === "Active")
    .map((project) => ({
      value: project.Id,
      label: `${project.Key} — ${project.Name}`,
    }));

  return (
    <Stack>
      <div>
        <Title order={1}>Unmapped</Title>
        <Text c="dimmed" mt={4}>
          Ветки, которые не совпали с шаблонами стадий и не были привязаны.
          Решение сохраняется правилом по репозиторию и ветке.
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

      {!canResolve ? (
        <Alert color="blue" variant="light">
          Разбирать очередь может тимлид, руководитель или администратор. Вы
          видите список активности без привязки.
        </Alert>
      ) : null}

      {items.length === 0 ? (
        <Card withBorder padding="lg">
          <Text c="dimmed">
            Очередь пуста: вся активность разложена по стадиям или
            проигнорирована.
          </Text>
        </Card>
      ) : (
        items.map((item) => (
          <UnmappedCard
            key={`${item.RepositoryUrl}:${item.Branch}`}
            item={item}
            stageOptions={stageOptions}
            projectOptions={projectOptions}
            canResolve={canResolve}
            busy={busy}
          />
        ))
      )}
    </Stack>
  );
}

function UnmappedCard({
  item,
  stageOptions,
  projectOptions,
  canResolve,
  busy,
}: {
  item: UnmappedItem;
  stageOptions: { value: string; label: string }[];
  projectOptions: { value: string; label: string }[];
  canResolve: boolean;
  busy: boolean;
}) {
  return (
    <Card withBorder padding="lg">
      <Stack>
        <Group justify="space-between" align="start">
          <div>
            <Group gap="xs">
              <Badge color="orange" variant="light">
                unmapped
              </Badge>
              <Code>{item.Branch || "(нет ветки)"}</Code>
            </Group>
            <Text size="sm" c="dimmed" mt={4}>
              {item.ProjectId ? (
                <>
                  проект:{" "}
                  <Link to={`/projects/${item.ProjectId}`}>
                    {item.ProjectName ?? item.ProjectKey}
                  </Link>
                </>
              ) : (
                "проект не определён"
              )}{" "}
              · репозиторий: <Code>{item.RepositoryUrl}</Code>
            </Text>
          </div>
          <Text size="sm" c="dimmed">
            {formatDateTime(item.FirstSeenAt)} →{" "}
            {formatDateTime(item.LastSeenAt)}
          </Text>
        </Group>

        <SimpleGrid cols={{ base: 2, sm: 4 }}>
          <Fact label="Ходы" value={item.Turns} />
          <Fact
            label="Активное время"
            value={formatDuration(item.ActiveSeconds)}
          />
          <Fact label="Токены" value={formatNumber(item.TokensTotal)} />
          <Fact
            label="Участники"
            value={
              item.Participants.map((p) => p.DisplayName || p.UserName).join(
                ", ",
              ) || "—"
            }
          />
        </SimpleGrid>

        {canResolve ? (
          <>
            <Divider />
            <SimpleGrid cols={{ base: 1, lg: 3 }}>
              <Form method="post">
                <input type="hidden" name="intent" value="link" />
                <input
                  type="hidden"
                  name="repositoryUrl"
                  value={item.RepositoryUrl}
                />
                <input type="hidden" name="branch" value={item.Branch} />
                <Stack gap="xs">
                  <NativeSelect
                    name="stageId"
                    label="Привязать к стадии"
                    data={[
                      { value: "", label: "— выберите —" },
                      ...stageOptions,
                    ]}
                    required
                  />
                  <Button type="submit" loading={busy}>
                    Привязать
                  </Button>
                </Stack>
              </Form>

              <Form method="post">
                <input type="hidden" name="intent" value="create-stage" />
                <input
                  type="hidden"
                  name="repositoryUrl"
                  value={item.RepositoryUrl}
                />
                <input type="hidden" name="branch" value={item.Branch} />
                <Stack gap="xs">
                  <NativeSelect
                    name="projectId"
                    label="Создать стадию в проекте"
                    defaultValue={item.ProjectId ?? ""}
                    data={[
                      { value: "", label: "— выберите —" },
                      ...projectOptions,
                    ]}
                    required
                  />
                  <Group grow align="end">
                    <TextInput name="key" label="Ключ" placeholder="из ветки" />
                    <TextInput
                      name="title"
                      label="Название"
                      placeholder="из ключа"
                    />
                  </Group>
                  <Button type="submit" variant="default" loading={busy}>
                    Создать и привязать
                  </Button>
                </Stack>
              </Form>

              <Form method="post">
                <input type="hidden" name="intent" value="ignore" />
                <input
                  type="hidden"
                  name="repositoryUrl"
                  value={item.RepositoryUrl}
                />
                <input type="hidden" name="branch" value={item.Branch} />
                <Stack gap="xs">
                  <Text size="sm" c="dimmed">
                    Игнорирование не меняет факты: ветка просто исчезает из
                    очереди.
                  </Text>
                  <Button
                    type="submit"
                    color="gray"
                    variant="light"
                    loading={busy}
                  >
                    Игнорировать ветку
                  </Button>
                </Stack>
              </Form>
            </SimpleGrid>
          </>
        ) : null}
      </Stack>
    </Card>
  );
}

function Fact({ label, value }: { label: string; value: React.ReactNode }) {
  return (
    <div>
      <Text size="xs" c="dimmed" tt="uppercase">
        {label}
      </Text>
      <Text fw={600}>{value}</Text>
    </div>
  );
}
