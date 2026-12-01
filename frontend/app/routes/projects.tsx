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
  useSearchParams,
} from "react-router";

import { apiContext, formProblem } from "~/api/api.server";
import {
  type DeveloperListItem,
  getDevelopers,
  getProjects,
  postProjects,
  type ProjectListItem,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDateTime } from "~/lib/dates";
import { formText, optionalText } from "~/lib/form";
import {
  canManageProjects,
  PROJECT_STATUS_COLORS,
  PROJECT_STATUS_LABELS,
} from "~/lib/projects";

import type { Route } from "./+types/projects";

export function meta() {
  return [{ title: "Проекты — DevPlan" }];
}

export async function loader({ request, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  const url = new URL(request.url);
  const q = url.searchParams.get("q")?.trim() || undefined;
  const statusParam = url.searchParams.get("status");
  const status =
    statusParam === "Active" || statusParam === "Archived"
      ? statusParam
      : undefined;
  const client = context.get(apiContext);
  const { data: projects, response } = await getProjects({
    client,
    query: { q, status, includeArchived: status === "Archived" },
  });
  if (!projects)
    throw new Response("Не удалось загрузить проекты.", {
      status: response?.status ?? 502,
    });

  let developers: DeveloperListItem[] = [];
  if (canManageProjects(user.Role)) {
    const { data: people, response: developersResponse } = await getDevelopers({
      client,
    });
    if (!people)
      throw new Response("Не удалось загрузить сотрудников.", {
        status: developersResponse?.status ?? 502,
      });
    developers = people;
  }

  return { user, projects, developers, q: q ?? "", status: status ?? "" };
}

type ActionResult = {
  ok?: string;
  error?: string;
  projectId?: string;
  errors?: Partial<Record<string, string>>;
};

export async function action({ request, context }: Route.ActionArgs) {
  const form = await request.formData();
  const intent = formText(form, "intent");
  if (intent !== "create")
    return data<ActionResult>(
      { error: "Неизвестное действие." },
      { status: 400 },
    );

  const repositoryUrl = optionalText(form, "repositoryUrl");
  const startDate = optionalText(form, "startDate");
  const dueDate = optionalText(form, "dueDate");
  const ownerId = optionalText(form, "ownerId");
  const client = context.get(apiContext);
  const {
    data: created,
    error,
    response,
  } = await postProjects({
    client,
    body: {
      Key: formText(form, "key").trim().toLowerCase(),
      Name: formText(form, "name").trim(),
      Description: optionalText(form, "description"),
      OwnerId: ownerId ?? null,
      StartDate: startDate ?? null,
      DueDate: dueDate ?? null,
      Repositories: repositoryUrl ? [{ Url: repositoryUrl }] : [],
    },
  });
  if (!created) {
    const problem = formProblem(error, "Не удалось создать проект.");
    return data<ActionResult>(
      { error: problem.error, errors: problem.errors },
      { status: response?.status ?? 502 },
    );
  }

  return data<ActionResult>({
    ok: `Проект «${created.Name}» создан.`,
    projectId: created.Id,
  });
}

/** Проекты: список с фильтрами и создание (руководитель и администратор). */
export default function Projects() {
  const { user, projects, developers, q, status } =
    useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const [searchParams] = useSearchParams();
  const busy = navigation.state === "submitting";
  const canManage = canManageProjects(user.Role);
  const errors = result?.errors ?? {};

  return (
    <Stack>
      <div>
        <Title order={1}>Проекты</Title>
        <Text c="dimmed" mt={4}>
          Проекты, репозитории и стадии. Ветки `stage/…` и `fix/…` сервер
          раскладывает по стадиям автоматически, остальное попадает в очередь
          unmapped.
        </Text>
      </div>

      {result?.error ? (
        <Alert color="red" role="alert">
          <Stack gap={4}>
            <Text>{result.error}</Text>
            {result.errors && Object.keys(result.errors).length > 0 ? (
              <ul style={{ margin: 0, paddingLeft: 18 }}>
                {Object.entries(result.errors).map(([field, message]) => (
                  <li key={field}>{message}</li>
                ))}
              </ul>
            ) : null}
          </Stack>
        </Alert>
      ) : null}
      {result?.ok ? (
        <Alert color="green" role="status">
          {result.ok}{" "}
          {result.projectId ? (
            <Link to={`/projects/${result.projectId}`}>Открыть карточку</Link>
          ) : null}
        </Alert>
      ) : null}

      <Card withBorder padding="md">
        <Form method="get">
          <Group align="end">
            <TextInput
              name="q"
              label="Поиск"
              placeholder="Ключ или название"
              defaultValue={searchParams.get("q") ?? ""}
            />
            <NativeSelect
              name="status"
              label="Статус"
              defaultValue={status}
              data={[
                { value: "", label: "Активные" },
                { value: "Active", label: "Активные" },
                { value: "Archived", label: "Архив" },
              ]}
            />
            <Button type="submit" variant="default">
              Показать
            </Button>
            {q || status ? (
              <Button component={Link} to="/projects" variant="subtle">
                Сбросить
              </Button>
            ) : null}
          </Group>
        </Form>
      </Card>

      {projects.length === 0 ? (
        <Card withBorder padding="lg">
          <Text c="dimmed">
            Проектов пока нет. Создайте первый проект и привяжите репозиторий,
            чтобы активность разработчиков легла в стадии.
          </Text>
        </Card>
      ) : (
        <Table.ScrollContainer minWidth={900}>
          <Table striped highlightOnHover verticalSpacing="sm">
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Ключ</Table.Th>
                <Table.Th>Проект</Table.Th>
                <Table.Th>Статус</Table.Th>
                <Table.Th>Владелец</Table.Th>
                <Table.Th>Стадии</Table.Th>
                <Table.Th>Участники</Table.Th>
                <Table.Th>Unmapped</Table.Th>
                <Table.Th>Последняя активность</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {projects.map((project) => (
                <ProjectRow key={project.Id} project={project} />
              ))}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      )}

      {canManage ? (
        <Card withBorder padding="lg" maw={820}>
          <Form method="post" key={result?.ok}>
            <input type="hidden" name="intent" value="create" />
            <Stack>
              <Title order={3}>Новый проект</Title>
              <SimpleGrid cols={{ base: 1, sm: 2 }}>
                <TextInput
                  name="key"
                  label="Ключ"
                  description="Строчные латинские буквы, цифры и дефис"
                  placeholder="accounting"
                  error={errors.Key}
                  required
                />
                <TextInput
                  name="name"
                  label="Название"
                  placeholder="Бухгалтерия"
                  error={errors.Name}
                  required
                />
                <NativeSelect
                  name="ownerId"
                  label="Владелец"
                  data={[
                    { value: "", label: "— не указан —" },
                    ...developers.map((person) => ({
                      value: person.Id,
                      label: `${person.DisplayName} (${person.UserName})`,
                    })),
                  ]}
                />
                <TextInput
                  name="repositoryUrl"
                  label="Репозиторий"
                  description="Можно добавить ещё в карточке проекта"
                  placeholder="https://git.example/team/repo.git"
                  error={errors["Repositories[0].Url"] ?? errors.Url}
                />
                <TextInput
                  name="startDate"
                  label="Начало"
                  type="date"
                  error={errors.StartDate}
                />
                <TextInput
                  name="dueDate"
                  label="Срок"
                  type="date"
                  error={errors.DueDate}
                />
              </SimpleGrid>
              <Textarea
                name="description"
                label="Описание"
                minRows={2}
                error={errors.Description}
              />
              <Group>
                <Button type="submit" loading={busy}>
                  Создать
                </Button>
              </Group>
            </Stack>
          </Form>
        </Card>
      ) : null}
    </Stack>
  );
}

function ProjectRow({ project }: { project: ProjectListItem }) {
  return (
    <Table.Tr>
      <Table.Td>
        <Text ff="monospace" size="sm">
          {project.Key}
        </Text>
      </Table.Td>
      <Table.Td>
        <Link to={`/projects/${project.Id}`}>{project.Name}</Link>
      </Table.Td>
      <Table.Td>
        <Badge color={PROJECT_STATUS_COLORS[project.Status]} variant="light">
          {PROJECT_STATUS_LABELS[project.Status]}
        </Badge>
      </Table.Td>
      <Table.Td>{project.OwnerName ?? "—"}</Table.Td>
      <Table.Td>
        {project.ActiveStages} / {project.TotalStages}
      </Table.Td>
      <Table.Td>{project.Participants}</Table.Td>
      <Table.Td>
        {project.UnmappedCount > 0 ? (
          <Badge color="orange" variant="light">
            {project.UnmappedCount}
          </Badge>
        ) : (
          "—"
        )}
      </Table.Td>
      <Table.Td>
        {project.LastActivityAt
          ? formatDateTime(project.LastActivityAt)
          : "нет данных"}
      </Table.Td>
    </Table.Tr>
  );
}
