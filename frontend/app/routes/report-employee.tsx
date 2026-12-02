import {
  Badge,
  Button,
  Card,
  Group,
  SimpleGrid,
  Stack,
  Table,
  Text,
  Title,
} from "@mantine/core";
import { Link, useLoaderData } from "react-router";

import { apiContext, problemMessage } from "~/api/api.server";
import {
  type EmployeeReportDay,
  type EmployeeReportStage,
  getReportsEmployeeByUserId,
  type RedmineLine,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDate, formatDateTime } from "~/lib/dates";
import {
  canViewReports,
  defaultReportRange,
  formatHours,
  formatMinutes,
  formatNumber,
  formatTokens,
  reportExportHref,
  roleLabel,
} from "~/lib/reports";

import type { Route } from "./+types/report-employee";

export function meta() {
  return [{ title: "Отчёт по сотруднику — DevPlan" }];
}

export async function loader({ params, request, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  const userId = params.userId;
  if (!userId) throw new Response("Не указан сотрудник.", { status: 404 });
  if (!canViewReports(user.Role) && user.Id !== userId)
    throw new Response("Отчёт другого сотрудника доступен тимлиду и выше.", {
      status: 403,
    });

  const url = new URL(request.url);
  const fallback = defaultReportRange();
  const from = url.searchParams.get("from") ?? fallback.from;
  const to = url.searchParams.get("to") ?? fallback.to;
  const client = context.get(apiContext);

  const {
    data: report,
    error,
    response,
  } = await getReportsEmployeeByUserId({
    client,
    path: { userId },
    query: { from, to },
  });
  if (!report)
    throw new Response(problemMessage(error, "Сотрудник не найден."), {
      status: response?.status ?? 502,
    });

  return { report, range: { from, to } };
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

function DayTable({ days }: { days: EmployeeReportDay[] }) {
  if (days.length === 0)
    return <Text c="dimmed">Активности за период нет.</Text>;
  return (
    <Table.ScrollContainer minWidth={760}>
      <Table striped verticalSpacing="xs">
        <Table.Thead>
          <Table.Tr>
            <Table.Th>Дата</Table.Th>
            <Table.Th>Токены</Table.Th>
            <Table.Th>Часы ИИ</Table.Th>
            <Table.Th>Ручные минуты</Table.Th>
            <Table.Th>Человеко-часы</Table.Th>
            <Table.Th>Сессии / ходы</Table.Th>
            <Table.Th>Коммиты</Table.Th>
          </Table.Tr>
        </Table.Thead>
        <Table.Tbody>
          {days.map((day) => (
            <Table.Tr key={day.Date}>
              <Table.Td>{formatDate(day.Date)}</Table.Td>
              <Table.Td>{formatTokens(day.TokensTotal)}</Table.Td>
              <Table.Td>{formatHours(day.ActiveHours)}</Table.Td>
              <Table.Td>{formatMinutes(day.ManualMinutes)}</Table.Td>
              <Table.Td>{formatHours(day.PeopleHours)}</Table.Td>
              <Table.Td>
                {day.Sessions} / {day.Turns}
              </Table.Td>
              <Table.Td>{day.Commits}</Table.Td>
            </Table.Tr>
          ))}
        </Table.Tbody>
      </Table>
    </Table.ScrollContainer>
  );
}

function StageTable({ stages }: { stages: EmployeeReportStage[] }) {
  if (stages.length === 0)
    return <Text c="dimmed">Активности по стадиям нет.</Text>;
  return (
    <Table.ScrollContainer minWidth={900}>
      <Table striped verticalSpacing="xs">
        <Table.Thead>
          <Table.Tr>
            <Table.Th>Проект</Table.Th>
            <Table.Th>Стадия</Table.Th>
            <Table.Th>Токены</Table.Th>
            <Table.Th>Часы ИИ</Table.Th>
            <Table.Th>Ручные минуты</Table.Th>
            <Table.Th>Человеко-часы</Table.Th>
            <Table.Th>Сессии / ходы</Table.Th>
            <Table.Th>Коммиты</Table.Th>
          </Table.Tr>
        </Table.Thead>
        <Table.Tbody>
          {stages.map((stage) => (
            <Table.Tr
              key={`${stage.StageId ?? "none"}-${stage.ProjectId ?? "none"}`}
            >
              <Table.Td>
                {stage.ProjectName ?? stage.ProjectKey ?? "—"}
              </Table.Td>
              <Table.Td>
                {stage.StageId ? (
                  <Link to={`/stages/${stage.StageId}`}>
                    {stage.StageTitle ?? stage.StageKey ?? "Стадия"}
                  </Link>
                ) : (
                  (stage.StageTitle ?? stage.StageKey ?? "Без стадии")
                )}
              </Table.Td>
              <Table.Td>{formatTokens(stage.TokensTotal)}</Table.Td>
              <Table.Td>{formatHours(stage.ActiveHours)}</Table.Td>
              <Table.Td>{formatMinutes(stage.ManualMinutes)}</Table.Td>
              <Table.Td>{formatHours(stage.PeopleHours)}</Table.Td>
              <Table.Td>
                {stage.Sessions} / {stage.Turns}
              </Table.Td>
              <Table.Td>{stage.Commits}</Table.Td>
            </Table.Tr>
          ))}
        </Table.Tbody>
      </Table>
    </Table.ScrollContainer>
  );
}

/** Отчёт по сотруднику за период: активность, токены, загрузка и Redmine. */
export default function ReportEmployee() {
  const { report, range } = useLoaderData<typeof loader>();
  const {
    User: user,
    Totals: totals,
    Days: days,
    Stages: stages,
    RedmineLine: redmineLine,
  } = report;
  const exportParams = {
    kind: "Employee" as const,
    userId: user.Id,
    from: range.from,
    to: range.to,
  };

  return (
    <Stack>
      <div>
        <Group justify="space-between" align="start">
          <div>
            <Group gap="xs">
              <Title order={1}>{user.DisplayName}</Title>
              <Badge variant="light">{roleLabel(user.Role)}</Badge>
            </Group>
            <Text size="sm" c="dimmed" mt={4}>
              {user.UserName} · {user.TimeZone} · ёмкость{" "}
              {formatMinutes(user.CapacityMinutesPerDay)} в день
            </Text>
            <Text size="xs" c="dimmed" mt={4}>
              Период {formatDate(report.From)} — {formatDate(report.To)} ·
              данные на {formatDateTime(report.GeneratedAt)}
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
          label="Токены"
          value={formatTokens(totals.TokensTotal)}
          hint={`Вход ${formatTokens(totals.TokensInput)} · выход ${formatTokens(totals.TokensOutput)}`}
        />
        <Metric
          label="Часы ИИ"
          value={formatHours(totals.ActiveHours)}
          hint={`${formatNumber(totals.Sessions)} сессий`}
        />
        <Metric
          label="Ручные часы"
          value={formatMinutes(totals.ManualMinutes)}
          hint={formatHours(totals.PeopleHours)}
        />
        <Metric
          label="Ходы / коммиты"
          value={`${formatNumber(totals.Turns)} / ${formatNumber(totals.Commits)}`}
          hint={`Активных дней: ${formatNumber(totals.ActiveDays)}`}
        />
      </SimpleGrid>

      <Card withBorder padding="md">
        <Title order={3} mb="xs">
          По дням
        </Title>
        <DayTable days={days} />
      </Card>

      <Card withBorder padding="md">
        <Title order={3} mb="xs">
          По стадиям
        </Title>
        <StageTable stages={stages} />
      </Card>

      <Card withBorder padding="md">
        <Title order={3} mb="xs">
          Строка отчёта
        </Title>
        <Redmine lines={[redmineLine]} />
      </Card>
    </Stack>
  );
}
