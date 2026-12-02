import {
  Badge,
  Button,
  Card,
  Group,
  NativeSelect,
  SimpleGrid,
  Stack,
  Table,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { Form, Link, useLoaderData } from "react-router";

import { apiContext, problemMessage } from "~/api/api.server";
import {
  getDevelopers,
  getProjects,
  getReportsAdoption,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDate, formatDateTime } from "~/lib/dates";
import {
  canViewReports,
  defaultReportRange,
  formatHours,
  formatNumber,
  formatPercent,
  formatTokens,
} from "~/lib/reports";

import type { Route } from "./+types/reports";

export function meta() {
  return [{ title: "Отчёты — DevPlan" }];
}

export async function loader({ request, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  if (!canViewReports(user.Role))
    throw new Response(
      "Отчёты доступны тимлиду, руководителю и администратору.",
      {
        status: 403,
      },
    );

  const url = new URL(request.url);
  const fallback = defaultReportRange();
  const from = url.searchParams.get("from") ?? fallback.from;
  const to = url.searchParams.get("to") ?? fallback.to;
  const client = context.get(apiContext);

  const [{ data: projects }, { data: developers }, adoptionResult] =
    await Promise.all([
      getProjects({ client, query: { includeArchived: true } }),
      getDevelopers({ client }),
      getReportsAdoption({ client, query: { from, to } }),
    ]);
  const { data: adoption, error, response } = adoptionResult;
  if (!adoption)
    throw new Response(
      problemMessage(error, "Не удалось загрузить отчёт о внедрении ИИ."),
      { status: response?.status ?? 502 },
    );

  const projectList = projects ?? [];
  const developerList = developers ?? [];
  return {
    user,
    projects: projectList,
    developers: developerList,
    adoption,
    range: { from, to },
    projectId:
      url.searchParams.get("projectId") ??
      (projectList.length > 0 ? projectList[0].Id : ""),
    userId:
      url.searchParams.get("userId") ??
      (developerList.length > 0 ? developerList[0].Id : ""),
  };
}

function Metric({
  label,
  value,
  hint,
  color,
}: {
  label: string;
  value: string;
  hint?: string;
  color?: string;
}) {
  return (
    <Card withBorder padding="md">
      <Stack gap={2}>
        <Text size="xs" c="dimmed" tt="uppercase">
          {label}
        </Text>
        <Text fz={24} fw={700} c={color}>
          {value}
        </Text>
        {hint ? (
          <Text size="xs" c="dimmed">
            {hint}
          </Text>
        ) : null}
      </Stack>
    </Card>
  );
}

/** Экран «Отчёты»: выбор проекта и сотрудника, период и внедрение ИИ. */
export default function Reports() {
  const { projects, developers, adoption, range, projectId, userId } =
    useLoaderData<typeof loader>();
  const employeeQuery = new URLSearchParams({
    from: range.from,
    to: range.to,
  }).toString();

  return (
    <Stack>
      <div>
        <Title order={1}>Отчёты</Title>
        <Text c="dimmed" mt={4}>
          Отчёт по проекту со стадиями, участниками и строкой Redmine; отчёт по
          сотруднику с днями и стадиями. Экспорт CSV и XLSX — из самого отчёта.
        </Text>
        <Text size="xs" c="dimmed" mt={4}>
          Данные на {formatDateTime(adoption.GeneratedAt)} · период{" "}
          {formatDate(adoption.From)} — {formatDate(adoption.To)}
        </Text>
      </div>

      <Card withBorder padding="md">
        <Form method="get">
          <Group align="end" gap="sm" wrap="wrap">
            <NativeSelect
              name="projectId"
              label="Проект"
              defaultValue={projectId}
              data={[
                { value: "", label: "Не выбран" },
                ...projects.map((project) => ({
                  value: project.Id,
                  label: `${project.Name} (${project.Key})`,
                })),
              ]}
            />
            <NativeSelect
              name="userId"
              label="Сотрудник"
              defaultValue={userId}
              data={[
                { value: "", label: "Не выбран" },
                ...developers.map((developer) => ({
                  value: developer.Id,
                  label: `${developer.DisplayName} (${developer.UserName})`,
                })),
              ]}
            />
            <TextInput
              label="С"
              type="date"
              name="from"
              defaultValue={range.from}
            />
            <TextInput
              label="По"
              type="date"
              name="to"
              defaultValue={range.to}
            />
            <Button type="submit">Показать</Button>
          </Group>
        </Form>

        <Group gap="sm" mt="md">
          {projectId ? (
            <Button
              component={Link}
              to={`/reports/project/${projectId}?includeClosed=1`}
              variant="light"
            >
              Открыть отчёт по проекту
            </Button>
          ) : (
            <Text size="sm" c="dimmed">
              Выберите проект, чтобы открыть отчёт.
            </Text>
          )}
          {userId ? (
            <Button
              component={Link}
              to={`/reports/employee/${userId}?${employeeQuery}`}
              variant="light"
            >
              Открыть отчёт по сотруднику
            </Button>
          ) : (
            <Text size="sm" c="dimmed">
              Выберите сотрудника, чтобы открыть отчёт.
            </Text>
          )}
        </Group>
      </Card>

      <div>
        <Title order={2} size="h3">
          Внедрение ИИ
        </Title>
        <Text size="sm" c="dimmed" mt={2}>
          Доля стадий с активностью ИИ, расход токенов и активное время за
          период.
        </Text>
      </div>

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 4 }}>
        <Metric
          label="Стадий"
          value={formatNumber(adoption.Stages)}
          hint={`С ИИ: ${formatNumber(adoption.StagesWithAi)}`}
        />
        <Metric
          label="Доля стадий с ИИ"
          value={formatPercent(adoption.StagesWithAiPercent)}
          color="teal"
        />
        <Metric
          label="Токены"
          value={formatTokens(adoption.Tokens)}
          hint={`На стадию с ИИ: ${formatTokens(adoption.TokensPerAiStage)}`}
        />
        <Metric
          label="Активное время"
          value={formatHours(adoption.ActiveHours)}
          hint={`${formatNumber(adoption.Sessions)} сессий`}
        />
      </SimpleGrid>

      <Card withBorder padding="md">
        <Title order={3} mb="xs">
          По проектам
        </Title>
        {adoption.Projects.length === 0 ? (
          <Text c="dimmed">За выбранный период данных по проектам нет.</Text>
        ) : (
          <Table.ScrollContainer minWidth={860}>
            <Table striped highlightOnHover verticalSpacing="sm">
              <Table.Thead>
                <Table.Tr>
                  <Table.Th>Проект</Table.Th>
                  <Table.Th>Стадии с ИИ</Table.Th>
                  <Table.Th>Токены</Table.Th>
                  <Table.Th>Активные часы</Table.Th>
                  <Table.Th>Сессии</Table.Th>
                  <Table.Th>Отчёт</Table.Th>
                </Table.Tr>
              </Table.Thead>
              <Table.Tbody>
                {adoption.Projects.map((project) => (
                  <Table.Tr key={project.ProjectId}>
                    <Table.Td>
                      <Text size="sm" fw={500}>
                        {project.ProjectName}
                      </Text>
                      <Text size="xs" c="dimmed">
                        {project.ProjectKey}
                      </Text>
                    </Table.Td>
                    <Table.Td>
                      <Badge
                        variant="light"
                        color={project.StagesWithAi > 0 ? "teal" : "gray"}
                      >
                        {project.StagesWithAi} из {project.Stages}
                      </Badge>
                    </Table.Td>
                    <Table.Td>{formatTokens(project.Tokens)}</Table.Td>
                    <Table.Td>{formatHours(project.ActiveHours)}</Table.Td>
                    <Table.Td>{formatNumber(project.Sessions)}</Table.Td>
                    <Table.Td>
                      <Link
                        to={`/reports/project/${project.ProjectId}?includeClosed=1`}
                      >
                        Открыть
                      </Link>
                    </Table.Td>
                  </Table.Tr>
                ))}
              </Table.Tbody>
            </Table>
          </Table.ScrollContainer>
        )}
      </Card>

      <Text size="xs" c="dimmed">
        Период отчёта — не больше 366 дней. Отчёт сотрудника доступен тимлиду и
        выше; сотрудник может открыть собственный отчёт по прямой ссылке.
      </Text>
    </Stack>
  );
}
