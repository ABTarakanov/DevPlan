import {
  Badge,
  Button,
  Card,
  Group,
  Progress,
  SimpleGrid,
  Stack,
  Table,
  Text,
  Title,
} from "@mantine/core";
import { Link, useLoaderData } from "react-router";

import { apiContext, problemMessage } from "~/api/api.server";
import {
  getReportsProjectByProjectId,
  type PlanFactRow,
  type ProjectParticipantRow,
  type RedmineLine,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDate, formatDateTime } from "~/lib/dates";
import { STAGE_STATUS_COLORS, STAGE_STATUS_LABELS } from "~/lib/projects";
import {
  canViewReports,
  DEVIATION_COLORS,
  DEVIATION_LABELS,
  formatHours,
  formatNumber,
  formatPercent,
  formatTokens,
  HEALTH_COLORS,
  HEALTH_LABELS,
  percentValue,
  reportExportHref,
  roleLabel,
} from "~/lib/reports";

import type { Route } from "./+types/report-project";

export function meta() {
  return [{ title: "Отчёт по проекту — DevPlan" }];
}

export async function loader({ params, request, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  if (!canViewReports(user.Role))
    throw new Response("Отчёт по проекту доступен тимлиду и выше.", {
      status: 403,
    });

  const projectId = params.projectId;
  if (!projectId) throw new Response("Не указан проект.", { status: 404 });
  const url = new URL(request.url);
  const includeClosed = url.searchParams.get("includeClosed") !== "0";
  const client = context.get(apiContext);

  const {
    data: report,
    error,
    response,
  } = await getReportsProjectByProjectId({
    client,
    path: { projectId },
    query: { includeClosed },
  });
  if (!report)
    throw new Response(problemMessage(error, "Проект не найден."), {
      status: response?.status ?? 502,
    });

  return { report, includeClosed };
}

function Metric({
  label,
  value,
  hint,
}: {
  label: string;
  value: string;
  hint?: string;
}) {
  return (
    <Card withBorder padding="md">
      <Stack gap={2}>
        <Text size="xs" c="dimmed" tt="uppercase">
          {label}
        </Text>
        <Text fz={24} fw={700}>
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

function Redmine({ lines }: { lines: RedmineLine[] }) {
  if (lines.length === 0) return <Text c="dimmed">Строк Redmine нет.</Text>;
  return (
    <Stack gap="xs">
      {lines.map((line) => (
        <Card withBorder padding="sm" key={line.Key}>
          <Text size="xs" c="dimmed">
            {line.Key} · {line.Title}
          </Text>
          <Text size="sm" style={{ whiteSpace: "pre-wrap" }}>
            {line.Text}
          </Text>
        </Card>
      ))}
    </Stack>
  );
}

function StageTable({ stages }: { stages: PlanFactRow[] }) {
  if (stages.length === 0)
    return <Text c="dimmed">В проекте нет стадий за выбранный период.</Text>;
  return (
    <Table.ScrollContainer minWidth={1300}>
      <Table striped highlightOnHover verticalSpacing="sm">
        <Table.Thead>
          <Table.Tr>
            <Table.Th>Стадия</Table.Th>
            <Table.Th>Статус</Table.Th>
            <Table.Th>План, токены</Table.Th>
            <Table.Th>Факт, токены</Table.Th>
            <Table.Th>Исполнение</Table.Th>
            <Table.Th>Часы ИИ</Table.Th>
            <Table.Th>Человеко-часы</Table.Th>
            <Table.Th>Срок / ETA</Table.Th>
            <Table.Th>Health</Table.Th>
            <Table.Th>Прогресс</Table.Th>
          </Table.Tr>
        </Table.Thead>
        <Table.Tbody>
          {stages.map((stage) => (
            <Table.Tr key={stage.StageId}>
              <Table.Td>
                <Link to={`/stages/${stage.StageId}`}>{stage.StageTitle}</Link>
                <Text size="xs" c="dimmed">
                  {stage.StageKey}
                </Text>
              </Table.Td>
              <Table.Td>
                <Badge
                  color={STAGE_STATUS_COLORS[stage.StageStatus]}
                  variant="light"
                >
                  {STAGE_STATUS_LABELS[stage.StageStatus]}
                </Badge>
              </Table.Td>
              <Table.Td>{formatTokens(stage.Plan.PlannedTokens)}</Table.Td>
              <Table.Td>
                {formatTokens(stage.Actual.TokensInPlanBasis)}
              </Table.Td>
              <Table.Td>
                <Badge
                  color={DEVIATION_COLORS[stage.Variance.Deviation]}
                  variant="light"
                >
                  {formatPercent(stage.Variance.TokensPercent)} ·{" "}
                  {DEVIATION_LABELS[stage.Variance.Deviation]}
                </Badge>
              </Table.Td>
              <Table.Td>{formatHours(stage.Actual.ActiveHours)}</Table.Td>
              <Table.Td>{formatHours(stage.Actual.PeopleHours)}</Table.Td>
              <Table.Td>
                <Text size="sm">
                  {stage.Plan.DueDate ? formatDate(stage.Plan.DueDate) : "—"}
                </Text>
                <Text size="xs" c="dimmed">
                  ETA{" "}
                  {stage.Forecast.EtaDate
                    ? formatDate(stage.Forecast.EtaDate)
                    : "—"}
                </Text>
              </Table.Td>
              <Table.Td>
                <Badge
                  color={HEALTH_COLORS[stage.Forecast.Health]}
                  variant="light"
                >
                  {HEALTH_LABELS[stage.Forecast.Health]}
                </Badge>
              </Table.Td>
              <Table.Td w={130}>
                <Progress
                  value={Math.min(
                    percentValue(stage.Plan.ProgressPercent) ?? 0,
                    100,
                  )}
                  size="sm"
                />
                <Text size="xs" c="dimmed">
                  {formatPercent(stage.Plan.ProgressPercent)}
                </Text>
              </Table.Td>
            </Table.Tr>
          ))}
        </Table.Tbody>
      </Table>
    </Table.ScrollContainer>
  );
}

function ParticipantTable({
  participants,
}: {
  participants: ProjectParticipantRow[];
}) {
  if (participants.length === 0)
    return <Text c="dimmed">Участников с активностью нет.</Text>;
  return (
    <Table.ScrollContainer minWidth={900}>
      <Table striped verticalSpacing="xs">
        <Table.Thead>
          <Table.Tr>
            <Table.Th>Участник</Table.Th>
            <Table.Th>Роль</Table.Th>
            <Table.Th>Токены</Table.Th>
            <Table.Th>Часы ИИ</Table.Th>
            <Table.Th>Ручные часы</Table.Th>
            <Table.Th>Сессии / ходы</Table.Th>
            <Table.Th>Коммиты</Table.Th>
            <Table.Th>Последняя активность</Table.Th>
          </Table.Tr>
        </Table.Thead>
        <Table.Tbody>
          {participants.map((participant) => (
            <Table.Tr key={participant.UserId}>
              <Table.Td>
                <Link to={`/reports/employee/${participant.UserId}`}>
                  {participant.DisplayName}
                </Link>
              </Table.Td>
              <Table.Td>{roleLabel(participant.Role)}</Table.Td>
              <Table.Td>{formatTokens(participant.Tokens)}</Table.Td>
              <Table.Td>{formatHours(participant.ActiveHours)}</Table.Td>
              <Table.Td>{formatHours(participant.PeopleHours)}</Table.Td>
              <Table.Td>
                {participant.Sessions} / {participant.Turns}
              </Table.Td>
              <Table.Td>{participant.Commits}</Table.Td>
              <Table.Td>
                {participant.LastActivityAt
                  ? formatDateTime(participant.LastActivityAt)
                  : "—"}
              </Table.Td>
            </Table.Tr>
          ))}
        </Table.Tbody>
      </Table>
    </Table.ScrollContainer>
  );
}

/** Отчёт по проекту: стадии, план / факт, участники и строка Redmine. */
export default function ReportProject() {
  const { report, includeClosed } = useLoaderData<typeof loader>();
  const {
    Project: project,
    Summary: summary,
    Stages: stages,
    Participants: participants,
    RedmineLines: redmineLines,
  } = report;
  const exportParams = {
    kind: "Project" as const,
    projectId: project.Id,
    includeClosed,
  };

  return (
    <Stack>
      <div>
        <Group justify="space-between" align="start">
          <div>
            <Group gap="xs">
              <Title order={1}>{project.Name}</Title>
              <Badge variant="light">{project.Key}</Badge>
            </Group>
            <Text size="sm" c="dimmed" mt={4}>
              {project.Status === "Archived" ? "Архив" : "Активен"}
              {project.OwnerName ? ` · владелец ${project.OwnerName}` : ""}
              {project.StartDate
                ? ` · старт ${formatDate(project.StartDate)}`
                : ""}
              {project.DueDate ? ` · срок ${formatDate(project.DueDate)}` : ""}
            </Text>
            <Text size="xs" c="dimmed" mt={4}>
              Данные на {formatDateTime(report.GeneratedAt)}
            </Text>
          </div>
          <Group gap="sm">
            <Button
              component="a"
              href={reportExportHref({ ...exportParams, format: "Csv" })}
              variant="light"
            >
              CSV
            </Button>
            <Button
              component="a"
              href={reportExportHref({ ...exportParams, format: "Xlsx" })}
              variant="light"
            >
              XLSX
            </Button>
            <Link to="/reports">← К отчётам</Link>
          </Group>
        </Group>
      </div>

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 5 }}>
        <Metric
          label="Стадии"
          value={formatNumber(summary.Stages)}
          hint={`Закрыто: ${formatNumber(summary.ClosedStages)}`}
        />
        <Metric
          label="Участники"
          value={formatNumber(summary.Participants)}
          hint="С активностью или в проекте"
        />
        <Metric
          label="Токены"
          value={formatTokens(summary.ActualTokens)}
          hint={`План ${formatTokens(summary.PlannedTokens)} · ${formatPercent(summary.TokensPercent)}`}
        />
        <Metric
          label="Часы ИИ"
          value={formatHours(summary.ActualActiveHours)}
          hint={`План ${formatHours(summary.PlannedActiveHours)}`}
        />
        <Metric
          label="Человеко-часы"
          value={formatHours(summary.ActualPeopleHours)}
          hint={`План ${formatHours(summary.PlannedPeopleHours)} · ${formatNumber(summary.Commits)} коммитов`}
        />
      </SimpleGrid>

      <Card withBorder padding="md">
        <Title order={3} mb="xs">
          Стадии
        </Title>
        <StageTable stages={stages} />
      </Card>

      <Card withBorder padding="md">
        <Title order={3} mb="xs">
          Участники
        </Title>
        <ParticipantTable participants={participants} />
      </Card>

      <Card withBorder padding="md">
        <Title order={3} mb="xs">
          Строка отчёта
        </Title>
        <Redmine lines={redmineLines} />
      </Card>
    </Stack>
  );
}
