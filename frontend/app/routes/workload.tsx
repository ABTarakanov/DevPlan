import {
  Alert,
  Badge,
  Button,
  Card,
  Group,
  NativeSelect,
  Progress,
  SimpleGrid,
  Stack,
  Table,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import {
  Form,
  Link,
  redirect,
  useLoaderData,
  useNavigation,
} from "react-router";

import { apiContext } from "~/api/api.server";
import {
  getProjects,
  getWorkload,
  type ProjectListItem,
  type WorkloadDay,
  type WorkloadMember,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { WorkloadExplainer } from "~/components/WorkloadExplainer";
import { formatDateTime, formatNumber } from "~/lib/dates";
import {
  ABSENCE_TYPE_LABELS,
  canViewTeam,
  defaultRange,
  formatMinutes,
  formatPercent,
  loadColor,
  percentValue,
  PRESENCE_COLORS,
  PRESENCE_LABELS,
} from "~/lib/workload";

import type { Route } from "./+types/workload";

export function meta() {
  return [{ title: "Занятость — DevPlan" }];
}

export async function loader({ request, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  // Сотруднику без прав на команду показываем его собственную карточку.
  if (!canViewTeam(user.Role)) return redirect(`/workload/${user.Id}`);

  const url = new URL(request.url);
  const range = defaultRange();
  const from = url.searchParams.get("from") ?? range.from;
  const to = url.searchParams.get("to") ?? range.to;
  const projectId = url.searchParams.get("projectId") || undefined;
  const client = context.get(apiContext);

  const [{ data: team, response }, { data: projects }] = await Promise.all([
    getWorkload({
      client,
      query: { from, to, projectId },
    }),
    getProjects({ client }),
  ]);
  if (!team)
    throw new Response("Не удалось загрузить занятость команды.", {
      status: response?.status ?? 502,
    });

  return {
    user,
    team,
    projects: projects ?? [],
    range: { from, to },
    projectId: projectId ?? "",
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
  hint: string;
  color?: string;
}) {
  return (
    <Card withBorder padding="md">
      <Stack gap={2}>
        <Text size="xs" c="dimmed" tt="uppercase">
          {label}
        </Text>
        <Text fz={26} fw={700} c={color}>
          {value}
        </Text>
        <Text size="xs" c="dimmed">
          {hint}
        </Text>
      </Stack>
    </Card>
  );
}

/** Полоска дней: цвет — загрузка дня, серый — выходной или нет активности. */
function DayStrip({ days }: { days: WorkloadDay[] }) {
  // Неделя и месяц видны целиком; длинный период (до 62 дней) сжимается до последних двух недель.
  const visible = days.length <= 31 ? days : days.slice(-14);
  return (
    <Group gap={2} wrap="nowrap">
      {visible.map((day) => {
        const percent = percentValue(day.LoadPercent);
        const color = day.CapacityMinutes === 0 ? "gray" : loadColor(percent);
        return (
          <Badge
            key={day.Date}
            size="xs"
            color={color}
            variant="filled"
            title={`${day.Date}: ${percent === null ? "нет ёмкости" : formatPercent(percent)}`}
            styles={{ label: { paddingInline: 6 } }}
          >
            {day.Date.slice(8)}
          </Badge>
        );
      })}
    </Group>
  );
}

function MemberRow({ member }: { member: WorkloadMember }) {
  const todayLoad = percentValue(member.Today.LoadPercent);
  const periodLoad = percentValue(member.Totals.LoadPercent);

  return (
    <Table.Tr>
      <Table.Td>
        <Link to={`/workload/${member.UserId}`}>{member.DisplayName}</Link>
        <Text size="xs" c="dimmed">
          {member.UserName} · {member.TimeZone}
        </Text>
      </Table.Td>
      <Table.Td>
        <Badge color={PRESENCE_COLORS[member.Presence]} variant="light">
          {PRESENCE_LABELS[member.Presence]}
        </Badge>
        {member.Today.IsAbsent ? (
          <Text size="xs" c="dimmed" mt={2}>
            {member.Today.AbsenceKind
              ? ABSENCE_TYPE_LABELS[member.Today.AbsenceKind]
              : "отсутствие"}
          </Text>
        ) : null}
        <Text size="xs" c="dimmed" mt={2}>
          {member.AgentLastSeenAt
            ? `связь ${formatDateTime(member.AgentLastSeenAt)}`
            : "агент ещё не подключался"}
        </Text>
      </Table.Td>
      <Table.Td>
        {member.Current ? (
          <>
            <Text size="sm">
              {member.Current.ProjectName ?? member.Current.ProjectKey ?? "—"}
            </Text>
            <Text size="xs" c="dimmed">
              {member.Current.StageTitle ??
                (member.Current.StageKey
                  ? `стадия ${member.Current.StageKey}`
                  : "стадия не определена")}
            </Text>
          </>
        ) : (
          <Text size="sm" c="dimmed">
            нет текущей активности
          </Text>
        )}
      </Table.Td>
      <Table.Td>
        <Text size="sm">
          {formatMinutes(member.Today.BusyMinutes)} /{" "}
          {formatMinutes(member.Today.CapacityMinutes)}
        </Text>
        <Progress
          value={Math.min(todayLoad ?? 0, 100)}
          color={loadColor(todayLoad)}
          size="xs"
          mt={4}
          w={120}
        />
        <Text size="xs" c="dimmed">
          {formatPercent(todayLoad)} · доля ИИ{" "}
          {formatPercent(percentValue(member.Today.AiSharePercent))}
        </Text>
      </Table.Td>
      <Table.Td>
        <Text size="sm">{formatPercent(periodLoad)}</Text>
        <Text size="xs" c="dimmed">
          ИИ {formatMinutes(member.Totals.ActiveMinutes)} · вручную{" "}
          {formatMinutes(member.Totals.ManualMinutes)}
        </Text>
        <Text size="xs" c="dimmed">
          {formatMinutes(member.Totals.BusyMinutes)} из{" "}
          {formatMinutes(member.Totals.CapacityMinutes)}
        </Text>
      </Table.Td>
      <Table.Td>
        <Text size="sm">{formatNumber(member.Totals.TokensTotal)}</Text>
        <Text size="xs" c="dimmed">
          {member.Totals.Sessions} сессий · {member.Totals.Commits} коммитов
        </Text>
      </Table.Td>
      <Table.Td>
        <DayStrip days={member.Days} />
      </Table.Td>
    </Table.Tr>
  );
}

/** Занятость команды: присутствие, текущая работа, день и итоги периода. */
export default function Workload() {
  const { user, team, projects, range, projectId } =
    useLoaderData<typeof loader>();
  const navigation = useNavigation();
  const busy = navigation.state === "loading";
  const members = team.Members;
  const online = members.filter((item) => item.Presence === "Online").length;
  const absent = members.filter((item) => item.Today.IsAbsent).length;
  const totalBusy = members.reduce(
    (sum, item) => sum + item.Totals.BusyMinutes,
    0,
  );
  const totalCapacity = members.reduce(
    (sum, item) => sum + item.Totals.CapacityMinutes,
    0,
  );
  const teamLoad =
    totalCapacity === 0 ? null : (totalBusy / totalCapacity) * 100;
  const totalTokens = members.reduce(
    (sum, item) => sum + item.Totals.TokensTotal,
    0,
  );

  return (
    <Stack>
      <div>
        <Title order={1}>Занятость</Title>
        <Text c="dimmed" mt={4}>
          Кто онлайн и над чем работает, сколько времени дала активность ИИ и
          ручные отметки. Загрузка может быть выше 100 %: часы складываются, а
          ёмкость уменьшается на отсутствия.
        </Text>
        <Text size="xs" c="dimmed" mt={4}>
          Данные на {formatDateTime(team.GeneratedAt)} · период {range.from} —{" "}
          {range.to}
        </Text>
      </div>

      <WorkloadExplainer />

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 5 }}>
        <Metric
          label="Сотрудники"
          value={String(members.length)}
          hint="Без заблокированных"
        />
        <Metric
          label="Онлайн"
          value={String(online)}
          hint="Heartbeat за 5 минут"
          color="green"
        />
        <Metric
          label="Отсутствуют"
          value={String(absent)}
          hint="Сегодня по календарю"
          color={absent > 0 ? "blue" : undefined}
        />
        <Metric
          label="Загрузка команды"
          value={formatPercent(teamLoad)}
          hint={`${formatMinutes(totalBusy)} из ${formatMinutes(totalCapacity)}`}
          color={loadColor(teamLoad)}
        />
        <Metric
          label="Токены"
          value={formatNumber(totalTokens)}
          hint="За выбранный период"
        />
      </SimpleGrid>

      <Card withBorder padding="md">
        <Form method="get">
          <Group align="end" gap="sm" wrap="wrap">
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
            <NativeSelect
              label="Проект"
              name="projectId"
              defaultValue={projectId}
              data={[
                { value: "", label: "Все проекты" },
                ...projects.map((project: ProjectListItem) => ({
                  value: project.Id,
                  label: `${project.Name} (${project.Key})`,
                })),
              ]}
            />
            <Button type="submit" loading={busy}>
              Показать
            </Button>
            <Button
              component={Link}
              to={`/workload/${user.Id}`}
              variant="light"
            >
              Моя карточка
            </Button>
          </Group>
        </Form>
      </Card>

      {members.length === 0 ? (
        <Alert color="gray" title="Нет данных">
          За выбранный период нет сотрудников с активностью или отсутствиями.
          Измените период или фильтр проекта.
        </Alert>
      ) : (
        <Table.ScrollContainer minWidth={1100}>
          <Table striped highlightOnHover verticalSpacing="sm">
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Сотрудник</Table.Th>
                <Table.Th>Присутствие</Table.Th>
                <Table.Th>Сейчас</Table.Th>
                <Table.Th>Сегодня</Table.Th>
                <Table.Th>За период</Table.Th>
                <Table.Th>Токены</Table.Th>
                <Table.Th>Дни</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {members.map((member) => (
                <MemberRow key={member.UserId} member={member} />
              ))}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      )}
    </Stack>
  );
}
