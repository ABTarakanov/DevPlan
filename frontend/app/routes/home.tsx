import {
  Anchor,
  Badge,
  Card,
  Group,
  SimpleGrid,
  Stack,
  Table,
  Text,
  Title,
} from "@mantine/core";
import { Link, useLoaderData } from "react-router";

import { apiContext } from "~/api/api.server";
import { getDashboard } from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDate, formatDateTime } from "~/lib/dates";
import {
  ALERT_SEVERITY_COLORS,
  ALERT_SEVERITY_LABELS,
  ALERT_TYPE_LABELS,
  canViewPlanFact,
  formatPercent,
  HEALTH_COLORS,
  HEALTH_LABELS,
} from "~/lib/metrics";

import type { Route } from "./+types/home";

export function meta() {
  return [{ title: "Обзор — DevPlan" }];
}

export async function loader({ context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  const { data, response } = await getDashboard({
    client: context.get(apiContext),
  });
  if (!data)
    throw new Response("Не удалось загрузить обзор.", {
      status: response?.status ?? 502,
    });
  return { user, dashboard: data };
}

function Metric({
  label,
  value,
  hint,
  tone,
}: {
  label: string;
  value: number;
  hint: string;
  tone?: string;
}) {
  return (
    <Card withBorder padding="lg">
      <Stack gap={4}>
        <Text size="xs" c="dimmed" tt="uppercase">
          {label}
        </Text>
        <Text fz={32} fw={700} c={tone}>
          {value}
        </Text>
        <Text size="xs" c="dimmed">
          {hint}
        </Text>
      </Stack>
    </Card>
  );
}

function Section({
  title,
  text,
  to,
}: {
  title: string;
  text: string;
  to: string;
}) {
  return (
    <Card withBorder padding="lg">
      <Stack gap="xs">
        <Title order={3}>
          <Anchor component={Link} to={to}>
            {title}
          </Anchor>
        </Title>
        <Text size="sm" c="dimmed">
          {text}
        </Text>
      </Stack>
    </Card>
  );
}

function HealthBadge({ health }: { health: keyof typeof HEALTH_LABELS }) {
  return (
    <Badge color={HEALTH_COLORS[health]} variant="light">
      {HEALTH_LABELS[health]}
    </Badge>
  );
}

export default function Home() {
  const { user, dashboard } = useLoaderData<typeof loader>();
  const canSeePlanFact = canViewPlanFact(user.Role);

  return (
    <Stack>
      <div>
        <Title order={1}>Обзор</Title>
        <Text c="dimmed" mt={4}>
          {user.DisplayName || user.UserName}, данные обновлены{" "}
          {formatDateTime(dashboard.GeneratedAt)}.
        </Text>
        <Text size="xs" c="dimmed" mt={4}>
          Риски и ETA считаются по базовому плану стадии; алерты обновляются
          фоновой задачей.
        </Text>
      </div>

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 5 }}>
        <Metric
          label="Проекты"
          value={dashboard.Projects}
          hint="Активные проекты"
        />
        <Metric
          label="Стадии"
          value={dashboard.Stages}
          hint="В работе, заготовке и приёмке"
        />
        <Metric
          label="В риске"
          value={dashboard.StagesAtRisk}
          hint="ETA позже срока в пределах порога"
          tone="orange"
        />
        <Metric
          label="Просрочено"
          value={dashboard.StagesOverdue}
          hint="Срок прошёл или ETA дальше порога"
          tone="red"
        />
        <Metric
          label="Завершения на неделе"
          value={dashboard.UpcomingCompletions.length}
          hint="ETA в ближайшие 7 дней"
        />
        <Metric
          label="Перегружены"
          value={dashboard.OverloadedPeople}
          hint="Загрузка сегодня выше 100 %"
          tone={dashboard.OverloadedPeople > 0 ? "orange" : undefined}
        />
        <Metric
          label="Алерты"
          value={dashboard.OpenAlerts}
          hint="Открытые и подтверждённые"
          tone={dashboard.OpenAlerts > 0 ? "red" : undefined}
        />
        <Metric
          label="Unmapped"
          value={dashboard.Unmapped}
          hint="Ветки без стадии"
        />
        <Metric
          label="Агенты онлайн"
          value={dashboard.AgentsOnline}
          hint="Heartbeat за последние 5 минут"
        />
        <Metric
          label="Пользователи"
          value={dashboard.Users}
          hint="Заведены в организации"
        />
      </SimpleGrid>

      <SimpleGrid cols={{ base: 1, md: 2 }}>
        <Section
          title="Проекты и стадии"
          text="Актуальные проекты, ветки, коммиты и состояние стадий."
          to="/projects"
        />
        <Section
          title="Планы"
          text="Сроки, оценки токенов и часов, шаги стадии и базовый план."
          to="/plans"
        />
        <Section
          title="Занятость"
          text="Кто онлайн, над чем работает, активное время и ручные отметки."
          to="/workload"
        />
        {canSeePlanFact ? (
          <Section
            title="План / факт"
            text="Отклонения по токенам и часам, ETA, уверенность и health стадии."
            to="/plan-fact"
          />
        ) : (
          <Section
            title="Мои данные"
            text="Свои сессии, токены, загрузка и ручные отметки."
            to={`/workload/${user.Id}`}
          />
        )}
      </SimpleGrid>

      <SimpleGrid cols={{ base: 1, lg: 2 }}>
        <Card withBorder padding="lg">
          <Stack>
            <Group justify="space-between">
              <Title order={3}>Ближайшие риски</Title>
              {canSeePlanFact ? (
                <Link to="/plan-fact">Все прогнозы</Link>
              ) : null}
            </Group>
            {dashboard.RiskStages.length === 0 ? (
              <Text c="dimmed">
                Стадий в риске и просрочке нет — по текущему прогнозу всё в
                плане.
              </Text>
            ) : (
              <Table verticalSpacing="xs">
                <Table.Thead>
                  <Table.Tr>
                    <Table.Th>Стадия</Table.Th>
                    <Table.Th>ETA</Table.Th>
                    <Table.Th>Срок</Table.Th>
                    <Table.Th>Health</Table.Th>
                  </Table.Tr>
                </Table.Thead>
                <Table.Tbody>
                  {dashboard.RiskStages.map((stage) => (
                    <Table.Tr key={stage.StageId}>
                      <Table.Td>
                        <Link to={`/stages/${stage.StageId}`}>
                          {stage.StageTitle}
                        </Link>
                        <Text size="xs" c="dimmed">
                          {stage.ProjectName} · {stage.StageKey}
                        </Text>
                      </Table.Td>
                      <Table.Td>
                        {stage.EtaDate ? formatDate(stage.EtaDate) : "—"}
                      </Table.Td>
                      <Table.Td>
                        {stage.DueDate ? formatDate(stage.DueDate) : "—"}
                      </Table.Td>
                      <Table.Td>
                        <HealthBadge health={stage.Health} />
                        <Text size="xs" c="dimmed" mt={2}>
                          {formatPercent(stage.ProgressPercent)}
                        </Text>
                      </Table.Td>
                    </Table.Tr>
                  ))}
                </Table.Tbody>
              </Table>
            )}
          </Stack>
        </Card>

        <Card withBorder padding="lg">
          <Stack>
            <Group justify="space-between">
              <Title order={3}>Завершения на неделе</Title>
              {canSeePlanFact ? (
                <Link to="/plan-fact">Все прогнозы</Link>
              ) : null}
            </Group>
            {dashboard.UpcomingCompletions.length === 0 ? (
              <Text c="dimmed">
                В ближайшие 7 дней прогноз не показывает завершений.
              </Text>
            ) : (
              <Stack gap="xs">
                {dashboard.UpcomingCompletions.map((stage) => (
                  <Group key={stage.StageId} justify="space-between">
                    <div>
                      <Link to={`/stages/${stage.StageId}`}>
                        {stage.StageTitle}
                      </Link>
                      <Text size="xs" c="dimmed">
                        {stage.ProjectName} · {stage.StageKey}
                      </Text>
                    </div>
                    <Group gap="xs">
                      <HealthBadge health={stage.Health} />
                      <Text size="sm">
                        {stage.EtaDate ? formatDate(stage.EtaDate) : "—"}
                      </Text>
                    </Group>
                  </Group>
                ))}
              </Stack>
            )}
          </Stack>
        </Card>
      </SimpleGrid>

      <SimpleGrid cols={{ base: 1, lg: canSeePlanFact ? 2 : 1 }}>
        <Card withBorder padding="lg">
          <Stack>
            <Group justify="space-between">
              <Title order={3}>Последние алерты</Title>
              {canSeePlanFact ? <Link to="/alerts">Все алерты</Link> : null}
            </Group>
            {dashboard.RecentAlerts.length === 0 ? (
              <Text c="dimmed">Алертов нет.</Text>
            ) : (
              <Stack gap="sm">
                {dashboard.RecentAlerts.map((alert) => (
                  <div key={alert.Id}>
                    <Group gap="xs">
                      <Badge
                        size="xs"
                        color={ALERT_SEVERITY_COLORS[alert.Severity]}
                        variant="light"
                      >
                        {ALERT_SEVERITY_LABELS[alert.Severity]}
                      </Badge>
                      <Text size="xs" c="dimmed">
                        {ALERT_TYPE_LABELS[alert.Type]} ·{" "}
                        {formatDateTime(alert.CreatedAt)}
                      </Text>
                    </Group>
                    <Text size="sm">{alert.Message}</Text>
                    {alert.Link ? <Link to={alert.Link}>Открыть</Link> : null}
                  </div>
                ))}
              </Stack>
            )}
          </Stack>
        </Card>

        {canSeePlanFact && dashboard.OverloadedPeople > 0 ? (
          <Card withBorder padding="lg">
            <Stack>
              <Group justify="space-between">
                <Title order={3}>Перегрузка сегодня</Title>
                <Link to="/workload">Занятость</Link>
              </Group>
              <Text size="sm">
                Сотрудников с загрузкой выше 100 %:{" "}
                <b>{dashboard.OverloadedPeople}</b>. Детализация — в карточках
                сотрудников.
              </Text>
            </Stack>
          </Card>
        ) : null}
      </SimpleGrid>
    </Stack>
  );
}
