import {
  Badge,
  Button,
  Card,
  Checkbox,
  Group,
  NativeSelect,
  Progress,
  SimpleGrid,
  Stack,
  Table,
  Text,
  Title,
} from "@mantine/core";
import { Form, Link, useLoaderData } from "react-router";

import { apiContext } from "~/api/api.server";
import { getPlanFact, getProjects, type PlanFactRow } from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDate, formatDateTime } from "~/lib/dates";
import {
  canViewPlanFact,
  CONFIDENCE_COLORS,
  CONFIDENCE_LABELS,
  DEVIATION_COLORS,
  DEVIATION_LABELS,
  FORECAST_METHOD_LABELS,
  formatHours,
  formatPercent,
  formatSignedDays,
  formatSignedHours,
  formatSignedTokens,
  formatTokens,
  formatVelocity,
  HEALTH_COLORS,
  HEALTH_LABELS,
  percentValue,
} from "~/lib/metrics";
import { TOKENS_BASIS_LABELS } from "~/lib/plans";
import { STAGE_STATUS_COLORS, STAGE_STATUS_LABELS } from "~/lib/projects";

import type { Route } from "./+types/plan-fact";

export function meta() {
  return [{ title: "План / факт — DevPlan" }];
}

export async function loader({ request, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  if (!canViewPlanFact(user.Role))
    throw new Response(
      "План / факт доступен тимлиду, руководителю и администратору.",
      { status: 403 },
    );

  const url = new URL(request.url);
  const projectId = url.searchParams.get("projectId") || undefined;
  const includeClosed = url.searchParams.get("includeClosed") === "1";
  const client = context.get(apiContext);
  const [planFact, projects] = await Promise.all([
    getPlanFact({ client, query: { projectId, includeClosed } }),
    getProjects({ client, query: { includeArchived: true } }),
  ]);
  if (!planFact.data)
    throw new Response("Не удалось загрузить план / факт.", {
      status: planFact.response?.status ?? 502,
    });

  return {
    user,
    planFact: planFact.data,
    projects: projects.data ?? [],
    projectId: projectId ?? "",
    includeClosed,
  };
}

/** План / факт по стадиям: отклонения, прогресс, ETA, метод, уверенность и health. */
export default function PlanFact() {
  const { planFact, projects, projectId, includeClosed } =
    useLoaderData<typeof loader>();
  const summary = planFact.Summary;
  const plannedRows = planFact.Rows.filter((row) => row.Plan.HasPlan);
  const plannedActiveHours = plannedRows.reduce(
    (sum, row) => sum + (percentValue(row.Plan.PlannedActiveHours) ?? 0),
    0,
  );
  const actualActiveHours = plannedRows.reduce(
    (sum, row) => sum + (percentValue(row.Actual.ActiveHours) ?? 0),
    0,
  );
  const plannedPeopleHours = plannedRows.reduce(
    (sum, row) => sum + (percentValue(row.Plan.PlannedPeopleHours) ?? 0),
    0,
  );
  const actualPeopleHours = plannedRows.reduce(
    (sum, row) => sum + (percentValue(row.Actual.PeopleHours) ?? 0),
    0,
  );

  return (
    <Stack>
      <div>
        <Title order={1}>План / факт</Title>
        <Text c="dimmed" mt={4}>
          Отклонения по токенам, активным и человеко-часам, ETA с методом и
          уверенностью, health стадии. Токены сравниваются в базе плана: «все
          токены» или «input + output».
        </Text>
        <Text size="xs" c="dimmed" mt={4}>
          Данные на {formatDateTime(planFact.GeneratedAt)} · пороги: риск от{" "}
          {formatPercent(planFact.Thresholds.PlanFactWarningPercent)}, критично
          от {formatPercent(planFact.Thresholds.PlanFactCriticalPercent)}.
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
                { value: "", label: "Все проекты" },
                ...projects.map((project) => ({
                  value: project.Id,
                  label: `${project.Name} (${project.Key})`,
                })),
              ]}
            />
            <Checkbox
              name="includeClosed"
              value="1"
              label="Показывать закрытые"
              defaultChecked={includeClosed}
            />
            <Button type="submit">Показать</Button>
            {projectId || includeClosed ? (
              <Button component={Link} to="/plan-fact" variant="subtle">
                Сбросить
              </Button>
            ) : null}
          </Group>
        </Form>
      </Card>

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 6 }}>
        <Fact label="Стадий" value={summary.TotalStages} />
        <Fact label="В графике" value={summary.OnTrack} tone="green" />
        <Fact label="В риске" value={summary.AtRisk} tone="orange" />
        <Fact label="Просрочено" value={summary.Overdue} tone="red" />
        <Fact
          label="Критичных отклонений"
          value={summary.CriticalDeviations}
          tone={summary.CriticalDeviations > 0 ? "red" : undefined}
        />
        <Fact label="Нет данных" value={summary.NoData} tone="gray" />
      </SimpleGrid>

      <Card withBorder padding="md">
        <Stack gap="xs">
          <Group gap="xl" wrap="wrap">
            <Text size="sm">
              Токены: план <b>{formatTokens(summary.PlannedTokens)}</b>, факт{" "}
              <b>{formatTokens(summary.ActualTokens)}</b>{" "}
              <Badge variant="light" color="blue">
                {formatPercent(summary.TokensPercent)}
              </Badge>
            </Text>
            <Text size="sm">
              Активные часы: план <b>{formatHours(plannedActiveHours)}</b>, факт{" "}
              <b>{formatHours(actualActiveHours)}</b>
            </Text>
            <Text size="sm">
              Человеко-часы: план <b>{formatHours(plannedPeopleHours)}</b>, факт{" "}
              <b>{formatHours(actualPeopleHours)}</b>
            </Text>
          </Group>
          <Text size="xs" c="dimmed">
            Часы в сводке считаются по стадиям с утверждённым планом. Стадии без
            плана показывают «план не задан», а не нули.
          </Text>
        </Stack>
      </Card>

      {planFact.Rows.length === 0 ? (
        <Card withBorder padding="lg">
          <Text c="dimmed">
            Стадий пока нет. Создайте проект и стадию, затем утвердите план —
            здесь появится план / факт.
          </Text>
        </Card>
      ) : (
        <Table.ScrollContainer minWidth={1380}>
          <Table striped highlightOnHover verticalSpacing="sm">
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Стадия</Table.Th>
                <Table.Th>План</Table.Th>
                <Table.Th>Факт</Table.Th>
                <Table.Th>Отклонение</Table.Th>
                <Table.Th>Прогресс</Table.Th>
                <Table.Th>ETA</Table.Th>
                <Table.Th>Health</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {planFact.Rows.map((row) => (
                <Row key={row.StageId} row={row} />
              ))}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      )}

      <Text size="xs" c="dimmed">
        ETA — оценка по текущей скорости за 14 дней, а не обещание. Health
        учитывает срок базового плана и порог риска организации. Снимок прогноза
        сохраняется раз в день и виден в карточке стадии.
      </Text>
    </Stack>
  );
}

function Row({ row }: { row: PlanFactRow }) {
  const {
    Plan: plan,
    Actual: actual,
    Variance: variance,
    Forecast: forecast,
  } = row;
  const progress = percentValue(plan.ProgressPercent);
  const eta = forecast.BeyondHorizon
    ? "> 1 года"
    : forecast.EtaDate
      ? formatDate(forecast.EtaDate)
      : "нет данных";

  return (
    <>
      <Table.Tr>
        <Table.Td>
          <Link to={`/stages/${row.StageId}`}>{row.StageTitle}</Link>
          <Text size="xs" c="dimmed">
            {row.ProjectName} ({row.ProjectKey}) · {row.StageKey}
          </Text>
          <Group gap={4} mt={4}>
            <Badge
              size="xs"
              color={STAGE_STATUS_COLORS[row.StageStatus]}
              variant="light"
            >
              {STAGE_STATUS_LABELS[row.StageStatus]}
            </Badge>
            <Badge
              size="xs"
              color={HEALTH_COLORS[forecast.Health]}
              variant="light"
            >
              {HEALTH_LABELS[forecast.Health]}
            </Badge>
          </Group>
          <Text size="xs" c="dimmed" mt={4}>
            {row.OwnerName ?? "ответственный не указан"}
          </Text>
        </Table.Td>
        <Table.Td>
          {plan.HasPlan ? (
            <Stack gap={2}>
              <Text size="sm">
                v{plan.Version}
                {plan.IsBaseline ? " · базовый" : ""} ·{" "}
                {formatTokens(plan.PlannedTokens)}
              </Text>
              <Text size="xs" c="dimmed">
                {plan.PlannedTokensBasis
                  ? TOKENS_BASIS_LABELS[plan.PlannedTokensBasis]
                  : "база не указана"}
              </Text>
              <Text size="xs" c="dimmed">
                {formatHours(plan.PlannedActiveHours)} ИИ ·{" "}
                {formatHours(plan.PlannedPeopleHours)} люди
              </Text>
              <Text size="xs" c="dimmed">
                календарь: {plan.PlannedCalendarDays ?? "—"} дн. · срок:{" "}
                {plan.DueDate ? formatDate(plan.DueDate) : "не задан"}
              </Text>
              <Text size="xs" c="dimmed">
                шаги: {plan.CompletedSteps} / {plan.TotalSteps}
              </Text>
            </Stack>
          ) : (
            <Text size="sm" c="dimmed">
              план не задан
            </Text>
          )}
        </Table.Td>
        <Table.Td>
          <Stack gap={2}>
            <Text size="sm">
              {formatTokens(actual.TokensInPlanBasis)}{" "}
              <Text span size="xs" c="dimmed">
                ({formatPercent(variance.TokensPercent)} плана)
              </Text>
            </Text>
            <Text size="xs" c="dimmed">
              всего {formatTokens(actual.TokensTotal)} · input + output{" "}
              {formatTokens(actual.TokensInput + actual.TokensOutput)}
            </Text>
            <Text size="xs" c="dimmed">
              {formatHours(actual.ActiveHours)} ИИ ·{" "}
              {formatHours(actual.PeopleHours)} люди
            </Text>
            <Text size="xs" c="dimmed">
              календарь: {actual.ActualCalendarDays ?? "—"} дн. ·{" "}
              {actual.Sessions} сессий · {actual.Turns} ходов · {actual.Commits}{" "}
              коммитов
            </Text>
          </Stack>
        </Table.Td>
        <Table.Td>
          {plan.HasPlan ? (
            <Stack gap={3}>
              <Badge
                color={DEVIATION_COLORS[variance.Deviation]}
                variant="light"
              >
                {DEVIATION_LABELS[variance.Deviation]}
              </Badge>
              <Text size="sm">
                {formatSignedTokens(variance.Tokens)} токенов
              </Text>
              <Text size="xs" c="dimmed">
                {formatPercent(variance.TokensPercent)} от плана
              </Text>
              <Text size="xs" c="dimmed">
                часы: {formatSignedHours(variance.ActiveHours)} / люди:{" "}
                {formatSignedHours(variance.PeopleHours)}
              </Text>
              <Text size="xs" c="dimmed">
                срок: {formatSignedDays(variance.CalendarDays)}
              </Text>
            </Stack>
          ) : (
            <Text size="sm" c="dimmed">
              —
            </Text>
          )}
        </Table.Td>
        <Table.Td>
          {progress === null ? (
            <Text size="sm" c="dimmed">
              нет данных
            </Text>
          ) : (
            <Stack gap={2} w={120}>
              <Progress value={progress} size="sm" />
              <Text size="xs" c="dimmed">
                {progress.toFixed(0)} %
              </Text>
              <Text size="xs" c="dimmed">
                шаги: {plan.CompletedSteps} / {plan.TotalSteps}
              </Text>
            </Stack>
          )}
        </Table.Td>
        <Table.Td>
          <Stack gap={2}>
            <Text size="sm">{eta}</Text>
            <Text size="xs" c="dimmed">
              метод: {FORECAST_METHOD_LABELS[forecast.Method]}
            </Text>
            <Badge
              size="xs"
              color={CONFIDENCE_COLORS[forecast.Confidence]}
              variant="light"
            >
              {CONFIDENCE_LABELS[forecast.Confidence]}
            </Badge>
            <Text size="xs" c="dimmed">
              скорость: {formatVelocity(forecast.Method, forecast.Velocity)}
            </Text>
            <Text size="xs" c="dimmed">
              осталось: {forecast.RemainingSteps ?? "—"} шагов ·{" "}
              {forecast.RemainingTokens === null ||
              forecast.RemainingTokens === undefined
                ? "—"
                : formatTokens(forecast.RemainingTokens)}{" "}
              токенов
            </Text>
          </Stack>
        </Table.Td>
        <Table.Td>
          <Badge
            color={HEALTH_COLORS[forecast.Health]}
            variant="light"
            size="sm"
          >
            {HEALTH_LABELS[forecast.Health]}
          </Badge>
          <Text size="xs" c="dimmed" mt={4}>
            срок: {forecast.DueDate ? formatDate(forecast.DueDate) : "не задан"}
          </Text>
        </Table.Td>
      </Table.Tr>
      <Table.Tr>
        <Table.Td colSpan={7}>
          <Text size="xs" c="dimmed">
            <b>Объяснение прогноза.</b> {forecast.Explanation}
          </Text>
        </Table.Td>
      </Table.Tr>
    </>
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
