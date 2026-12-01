import {
  Alert,
  Badge,
  Button,
  Card,
  Checkbox,
  Code,
  Divider,
  Group,
  NativeSelect,
  SimpleGrid,
  Stack,
  Table,
  Text,
  Textarea,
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
  deleteProjectsByIdRepositoriesByRepositoryId,
  type DeveloperListItem,
  getDevelopers,
  getProjectsById,
  patchProjectsById,
  postProjectsByIdArchive,
  postProjectsByIdRepositories,
  postProjectsByIdUnarchive,
  postProjectsByProjectIdStages,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { CommitTable } from "~/components/CommitTable";
import { ModelUsageTable } from "~/components/ModelUsageTable";
import {
  formatDate,
  formatDateTime,
  formatDuration,
  formatNumber,
} from "~/lib/dates";
import { formBool, formText, optionalText } from "~/lib/form";
import {
  canManageProjects,
  canManageStages,
  PROJECT_STATUS_COLORS,
  PROJECT_STATUS_LABELS,
  STAGE_STATUS_COLORS,
  STAGE_STATUS_LABELS,
} from "~/lib/projects";

import type { Route } from "./+types/project";

export function meta() {
  return [{ title: "Проект — DevPlan" }];
}

export async function loader({ params, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  const client = context.get(apiContext);
  const { data: project, response } = await getProjectsById({
    client,
    path: { id: params.id },
  });
  if (!project)
    throw new Response("Проект не найден.", {
      status: response?.status ?? 502,
    });

  let developers: DeveloperListItem[] = [];
  if (canManageStages(user.Role)) {
    const { data: people } = await getDevelopers({ client });
    developers = people ?? [];
  }

  return { user, project, developers };
}

type ActionResult = {
  ok?: string;
  error?: string;
  stageId?: string;
};

export async function action({ params, request, context }: Route.ActionArgs) {
  const projectId = params.id;
  if (!projectId)
    return data<ActionResult>({ error: "Не указан проект." }, { status: 400 });
  const form = await request.formData();
  const intent = formText(form, "intent");
  const client = context.get(apiContext);

  if (intent === "update") {
    const memberIds = form
      .getAll("memberId")
      .filter((value): value is string => typeof value === "string");
    const {
      data: updated,
      error,
      response,
    } = await patchProjectsById({
      client,
      path: { id: projectId },
      body: {
        Name: formText(form, "name").trim(),
        Description: formText(form, "description").trim(),
        OwnerId: optionalText(form, "ownerId") ?? null,
        ClearOwner: formBool(form, "clearOwner"),
        StartDate: optionalText(form, "startDate") ?? null,
        DueDate: optionalText(form, "dueDate") ?? null,
        ClearDates: formBool(form, "clearDates"),
        MemberIds: memberIds,
      },
    });
    if (!updated)
      return failure(error, response?.status, "Не удалось изменить проект.");
    return data<ActionResult>({ ok: "Проект обновлён." });
  }

  if (intent === "archive" || intent === "unarchive") {
    if (intent === "archive") {
      const { error, response } = await postProjectsByIdArchive({
        client,
        path: { id: projectId },
        body: { Reason: formText(form, "reason").trim() },
      });
      if (!response?.ok)
        return failure(
          error,
          response?.status,
          "Не удалось архивировать проект.",
        );
      return data<ActionResult>({ ok: "Проект в архиве. Данные сохранены." });
    }

    const { error, response } = await postProjectsByIdUnarchive({
      client,
      path: { id: projectId },
    });
    if (!response?.ok)
      return failure(error, response?.status, "Не удалось вернуть проект.");
    return data<ActionResult>({ ok: "Проект возвращён из архива." });
  }

  if (intent === "add-repository") {
    const {
      data: repository,
      error,
      response,
    } = await postProjectsByIdRepositories({
      client,
      path: { id: projectId },
      body: {
        Url: formText(form, "url").trim(),
        DefaultBranch: optionalText(form, "defaultBranch") ?? null,
        StagePattern: optionalText(form, "stagePattern") ?? null,
        FixPattern: optionalText(form, "fixPattern") ?? null,
      },
    });
    if (!repository)
      return failure(
        error,
        response?.status,
        "Не удалось добавить репозиторий.",
      );
    return data<ActionResult>({
      ok: `Репозиторий ${repository.Url} добавлен, история перепривязана.`,
    });
  }

  if (intent === "remove-repository") {
    const { error, response } =
      await deleteProjectsByIdRepositoriesByRepositoryId({
        client,
        path: {
          id: projectId,
          repositoryId: formText(form, "repositoryId"),
        },
      });
    if (!response?.ok)
      return failure(error, response?.status, "Не удалось убрать репозиторий.");
    return data<ActionResult>({ ok: "Репозиторий убран из проекта." });
  }

  if (intent === "create-stage") {
    const {
      data: stage,
      error,
      response,
    } = await postProjectsByProjectIdStages({
      client,
      path: { projectId },
      body: {
        Key: formText(form, "key").trim(),
        Title: formText(form, "title").trim(),
        Branch: optionalText(form, "branch") ?? null,
        OwnerId: optionalText(form, "ownerId") ?? null,
        PlannedStart: optionalText(form, "plannedStart") ?? null,
        PlannedEnd: optionalText(form, "plannedEnd") ?? null,
      },
    });
    if (!stage)
      return failure(error, response?.status, "Не удалось создать стадию.");
    return data<ActionResult>({
      ok: `Стадия «${stage.Title}» создана.`,
      stageId: stage.Id,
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

/** Карточка проекта: настройки, репозитории, участники, стадии и последние коммиты. */
export default function Project() {
  const { user, project, developers } = useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const busy = navigation.state === "submitting";
  const canEdit = canManageProjects(user.Role);
  const canStages = canManageStages(user.Role);
  const facts = project.Facts;

  return (
    <Stack>
      <div>
        <Group justify="space-between" align="start">
          <div>
            <Group gap="xs">
              <Title order={1}>{project.Name}</Title>
              <Badge
                color={PROJECT_STATUS_COLORS[project.Status]}
                variant="light"
              >
                {PROJECT_STATUS_LABELS[project.Status]}
              </Badge>
            </Group>
            <Group gap="sm" mt={4}>
              <Code>{project.Key}</Code>
              <Text size="sm" c="dimmed">
                владелец: {project.OwnerName ?? "не указан"}
              </Text>
              <Text size="sm" c="dimmed">
                {project.StartDate ? formatDate(project.StartDate) : "—"} →{" "}
                {project.DueDate ? formatDate(project.DueDate) : "—"}
              </Text>
            </Group>
          </div>
          <Link to="/projects">← Все проекты</Link>
        </Group>
        {project.Description ? (
          <Text mt="sm">{project.Description}</Text>
        ) : null}
      </div>

      {project.ArchivedAt ? (
        <Alert color="gray" title="Проект в архиве">
          <Stack gap="xs">
            <Text>
              {project.ArchiveReason ?? "Причина не указана"}. Архивирован{" "}
              {formatDateTime(project.ArchivedAt)}.
            </Text>
            {canEdit ? (
              <Form method="post">
                <input type="hidden" name="intent" value="unarchive" />
                <Button type="submit" size="xs" loading={busy}>
                  Вернуть из архива
                </Button>
              </Form>
            ) : null}
          </Stack>
        </Alert>
      ) : null}

      {result?.error ? (
        <Alert color="red" role="alert">
          {result.error}
        </Alert>
      ) : null}
      {result?.ok ? (
        <Alert color="green" role="status">
          {result.ok}{" "}
          {result.stageId ? (
            <Link to={`/stages/${result.stageId}`}>Открыть стадию</Link>
          ) : null}
        </Alert>
      ) : null}

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 6 }}>
        <Fact label="Активные стадии" value={facts.ActiveStages} />
        <Fact label="Всего стадий" value={facts.TotalStages} />
        <Fact label="Участники" value={facts.Participants} />
        <Fact label="Сессии" value={facts.Sessions} />
        <Fact label="Ходы" value={facts.Turns} />
        <Fact label="Токены" value={formatNumber(facts.TokensTotal)} />
        <Fact
          label="Активное время"
          value={formatDuration(facts.ActiveSeconds)}
        />
        <Fact label="Коммиты" value={facts.Commits} />
        <Fact
          label="Unmapped"
          value={
            facts.UnmappedCount > 0 ? (
              <Link to="/unmapped">{facts.UnmappedCount}</Link>
            ) : (
              facts.UnmappedCount
            )
          }
        />
        <Fact
          label="Последняя активность"
          value={
            facts.LastActivityAt ? formatDateTime(facts.LastActivityAt) : "—"
          }
        />
      </SimpleGrid>

      <Card withBorder padding="lg">
        <Stack>
          <Group justify="space-between">
            <Title order={3}>Планы</Title>
            <Link to="/plans">Все планы</Link>
          </Group>
          {project.PlanProgress ? (
            <>
              <SimpleGrid cols={{ base: 2, sm: 4 }}>
                <Fact
                  label="Стадий с активным планом"
                  value={`${String(project.PlanProgress.StagesWithActivePlan)} / ${String(project.PlanProgress.TotalStages)}`}
                />
                <Fact
                  label="Шагов"
                  value={`${String(project.PlanProgress.CompletedSteps)} / ${String(project.PlanProgress.TotalSteps)}`}
                />
                <Fact
                  label="Прогресс"
                  value={
                    project.PlanProgress.ProgressPercent === null
                      ? "нет данных"
                      : `${Number(project.PlanProgress.ProgressPercent).toFixed(0)} %`
                  }
                />
              </SimpleGrid>
              {project.PlanProgress.StagesWithActivePlan === 0 ? (
                <Text size="sm" c="dimmed">
                  Активных планов пока нет: создайте черновик в карточке стадии
                  или на экране «Планы».
                </Text>
              ) : null}
            </>
          ) : (
            <Text c="dimmed">Планы не заданы.</Text>
          )}
        </Stack>
      </Card>

      <Card withBorder padding="lg">
        <Stack>
          <Title order={3}>Модели</Title>
          <Text size="sm" c="dimmed">
            Токены по каждой модели, которая работала в проекте.
          </Text>
          <ModelUsageTable models={project.Models} />
        </Stack>
      </Card>

      <Card withBorder padding="lg">
        <Stack>
          <Group justify="space-between">
            <Title order={3}>Стадии</Title>
            <Text size="sm" c="dimmed">
              Ветки распознаются автоматически; план и прогресс ведутся вручную.
            </Text>
          </Group>
          {project.Stages.length === 0 ? (
            <Text c="dimmed">
              Стадий пока нет. Создайте стадию или дождитесь активности в ветке
              `stage/…`.
            </Text>
          ) : (
            <Table.ScrollContainer minWidth={960}>
              <Table striped verticalSpacing="xs">
                <Table.Thead>
                  <Table.Tr>
                    <Table.Th>Ключ</Table.Th>
                    <Table.Th>Стадия</Table.Th>
                    <Table.Th>Статус</Table.Th>
                    <Table.Th>План</Table.Th>
                    <Table.Th>Ветка</Table.Th>
                    <Table.Th>Ответственный</Table.Th>
                    <Table.Th>Ходы</Table.Th>
                    <Table.Th>Токены</Table.Th>
                    <Table.Th>Коммиты</Table.Th>
                    <Table.Th>Активность</Table.Th>
                  </Table.Tr>
                </Table.Thead>
                <Table.Tbody>
                  {project.Stages.map((stage) => (
                    <Table.Tr key={stage.Id}>
                      <Table.Td>
                        <Code>{stage.Key}</Code>
                      </Table.Td>
                      <Table.Td>
                        <Link to={`/stages/${stage.Id}`}>{stage.Title}</Link>
                      </Table.Td>
                      <Table.Td>
                        <Badge
                          color={STAGE_STATUS_COLORS[stage.Status]}
                          variant="light"
                        >
                          {STAGE_STATUS_LABELS[stage.Status]}
                        </Badge>
                      </Table.Td>
                      <Table.Td>
                        {stage.ActivePlan ? (
                          <Link to={`/plans/${stage.Id}`}>
                            v{stage.ActivePlan.Version} ·{" "}
                            {stage.ActivePlan.ProgressPercent === null
                              ? "нет данных"
                              : `${Number(stage.ActivePlan.ProgressPercent).toFixed(0)} %`}
                          </Link>
                        ) : stage.LatestPlan ? (
                          <Link to={`/plans/${stage.Id}`}>
                            черновик v{stage.LatestPlan.Version}
                          </Link>
                        ) : (
                          <Text size="sm" c="dimmed">
                            не задан
                          </Text>
                        )}
                      </Table.Td>
                      <Table.Td>
                        <Text size="sm" ff="monospace">
                          {stage.Branch ?? "—"}
                        </Text>
                      </Table.Td>
                      <Table.Td>{stage.OwnerName ?? "—"}</Table.Td>
                      <Table.Td>{stage.Turns}</Table.Td>
                      <Table.Td>{formatNumber(stage.TokensTotal)}</Table.Td>
                      <Table.Td>{stage.Commits}</Table.Td>
                      <Table.Td>
                        {stage.LastActivityAt
                          ? formatDateTime(stage.LastActivityAt)
                          : "—"}
                      </Table.Td>
                    </Table.Tr>
                  ))}
                </Table.Tbody>
              </Table>
            </Table.ScrollContainer>
          )}

          {canStages && !project.ArchivedAt ? (
            <>
              <Divider />
              <Form method="post" key={result?.ok}>
                <input type="hidden" name="intent" value="create-stage" />
                <Stack>
                  <Title order={4}>Новая стадия</Title>
                  <SimpleGrid cols={{ base: 1, sm: 2, lg: 4 }}>
                    <TextInput
                      name="key"
                      label="Ключ"
                      placeholder="02c"
                      required
                    />
                    <TextInput
                      name="title"
                      label="Название"
                      placeholder="Печатные формы"
                      required
                    />
                    <TextInput
                      name="branch"
                      label="Ветка"
                      placeholder="stage/02c-pechatnye-formy"
                    />
                    <NativeSelect
                      name="ownerId"
                      label="Ответственный"
                      data={[
                        { value: "", label: "— не указан —" },
                        ...developers.map((person) => ({
                          value: person.Id,
                          label: `${person.DisplayName} (${person.UserName})`,
                        })),
                      ]}
                    />
                    <TextInput
                      name="plannedStart"
                      label="Плановое начало"
                      type="date"
                    />
                    <TextInput
                      name="plannedEnd"
                      label="Плановый срок"
                      type="date"
                    />
                  </SimpleGrid>
                  <Group>
                    <Button type="submit" loading={busy}>
                      Создать стадию
                    </Button>
                  </Group>
                </Stack>
              </Form>
            </>
          ) : null}
        </Stack>
      </Card>

      <SimpleGrid cols={{ base: 1, lg: 2 }}>
        <Card withBorder padding="lg">
          <Stack>
            <Title order={3}>Репозитории</Title>
            {project.Repositories.length === 0 ? (
              <Text c="dimmed">
                Репозиториев нет: активность не привяжется к проекту.
              </Text>
            ) : (
              <Stack gap="sm">
                {project.Repositories.map((repository) => (
                  <Card key={repository.Id} withBorder padding="sm">
                    <Group justify="space-between" align="start">
                      <div>
                        <Code>{repository.Url}</Code>
                        <Text size="xs" c="dimmed" mt={4}>
                          стадии: {repository.StagePattern}
                        </Text>
                        <Text size="xs" c="dimmed">
                          фиксы: {repository.FixPattern}
                        </Text>
                      </div>
                      {canEdit ? (
                        <Form method="post">
                          <input
                            type="hidden"
                            name="intent"
                            value="remove-repository"
                          />
                          <input
                            type="hidden"
                            name="repositoryId"
                            value={repository.Id}
                          />
                          <Button
                            type="submit"
                            color="red"
                            variant="subtle"
                            size="xs"
                            loading={busy}
                          >
                            Убрать
                          </Button>
                        </Form>
                      ) : null}
                    </Group>
                  </Card>
                ))}
              </Stack>
            )}

            {canEdit ? (
              <>
                <Divider />
                <Form method="post" key={result?.ok}>
                  <input type="hidden" name="intent" value="add-repository" />
                  <Stack>
                    <Title order={4}>Добавить репозиторий</Title>
                    <TextInput
                      name="url"
                      label="URL"
                      placeholder="https://git.example/team/repo.git"
                      required
                    />
                    <SimpleGrid cols={{ base: 1, sm: 2 }}>
                      <TextInput
                        name="stagePattern"
                        label="Шаблон стадии"
                        placeholder="^stage/(?<key>[0-9]+[a-z]?)-"
                      />
                      <TextInput
                        name="fixPattern"
                        label="Шаблон фикса"
                        placeholder="^fix/(?<key>.+)$"
                      />
                    </SimpleGrid>
                    <Group>
                      <Button type="submit" variant="default" loading={busy}>
                        Добавить и перепривязать
                      </Button>
                    </Group>
                  </Stack>
                </Form>
              </>
            ) : null}
          </Stack>
        </Card>

        <Card withBorder padding="lg">
          <Stack>
            <Title order={3}>Участники</Title>
            {project.Participants.length === 0 ? (
              <Text c="dimmed">Активности участников пока нет.</Text>
            ) : (
              <Stack gap={4}>
                {project.Participants.map((participant) => (
                  <Text key={participant.UserId}>
                    {participant.DisplayName || participant.UserName}
                  </Text>
                ))}
              </Stack>
            )}
            {project.Members.length > 0 ? (
              <>
                <Text size="sm" c="dimmed">
                  В составе проекта:
                </Text>
                <Stack gap={2}>
                  {project.Members.map((member) => (
                    <Text size="sm" key={member.UserId}>
                      {member.DisplayName || member.UserName}
                    </Text>
                  ))}
                </Stack>
              </>
            ) : null}
          </Stack>
        </Card>
      </SimpleGrid>

      <Card withBorder padding="lg">
        <Stack>
          <Title order={3}>Последние коммиты</Title>
          <CommitTable commits={project.RecentCommits} showStage />
        </Stack>
      </Card>

      {canEdit ? (
        <Card withBorder padding="lg">
          <Form method="post" key={`edit-${project.UpdatedAt}`}>
            <input type="hidden" name="intent" value="update" />
            <Stack>
              <Title order={3}>Настройки проекта</Title>
              <SimpleGrid cols={{ base: 1, sm: 2 }}>
                <TextInput
                  name="name"
                  label="Название"
                  defaultValue={project.Name}
                  required
                />
                <NativeSelect
                  name="ownerId"
                  label="Владелец"
                  defaultValue={project.OwnerId ?? ""}
                  data={[
                    { value: "", label: "— не указан —" },
                    ...developers.map((person) => ({
                      value: person.Id,
                      label: `${person.DisplayName} (${person.UserName})`,
                    })),
                  ]}
                />
                <TextInput
                  name="startDate"
                  label="Начало"
                  type="date"
                  defaultValue={project.StartDate ?? ""}
                />
                <TextInput
                  name="dueDate"
                  label="Срок"
                  type="date"
                  defaultValue={project.DueDate ?? ""}
                />
              </SimpleGrid>
              <Textarea
                name="description"
                label="Описание"
                minRows={2}
                defaultValue={project.Description}
              />
              <Group gap="lg">
                <Checkbox name="clearOwner" label="Без владельца" />
                <Checkbox name="clearDates" label="Очистить даты" />
              </Group>
              <div>
                <Text size="sm" fw={500} mb={4}>
                  Участники
                </Text>
                <SimpleGrid cols={{ base: 1, sm: 2, lg: 3 }}>
                  {developers.map((person) => (
                    <Checkbox
                      key={person.Id}
                      name="memberId"
                      value={person.Id}
                      label={`${person.DisplayName} (${person.UserName})`}
                      defaultChecked={project.Members.some(
                        (member) => member.UserId === person.Id,
                      )}
                    />
                  ))}
                </SimpleGrid>
              </div>
              <Group>
                <Button type="submit" loading={busy}>
                  Сохранить
                </Button>
              </Group>
            </Stack>
          </Form>
        </Card>
      ) : null}

      {canEdit && !project.ArchivedAt ? (
        <Card withBorder padding="lg">
          <Form method="post">
            <input type="hidden" name="intent" value="archive" />
            <Stack>
              <Title order={3}>Архив</Title>
              <Text size="sm" c="dimmed">
                Проект скроется из активного списка, но стадии, коммиты и
                история останутся.
              </Text>
              <TextInput
                name="reason"
                label="Причина"
                placeholder="Проект передан в поддержку"
                required
              />
              <Group>
                <Button
                  type="submit"
                  color="red"
                  variant="light"
                  loading={busy}
                >
                  Архивировать проект
                </Button>
              </Group>
            </Stack>
          </Form>
        </Card>
      ) : null}
    </Stack>
  );
}

function Fact({ label, value }: { label: string; value: React.ReactNode }) {
  return (
    <Card withBorder padding="sm">
      <Text size="xs" c="dimmed" tt="uppercase">
        {label}
      </Text>
      <Text fw={600}>{value}</Text>
    </Card>
  );
}
