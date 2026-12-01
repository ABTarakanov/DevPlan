import {
  Badge,
  Card,
  Group,
  SimpleGrid,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import { Link, useLoaderData } from "react-router";

import { apiContext } from "~/api/api.server";
import { getDashboard } from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDateTime } from "~/lib/dates";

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
}: {
  label: string;
  value: number;
  hint: string;
}) {
  return (
    <Card withBorder padding="lg">
      <Stack gap={4}>
        <Text size="xs" c="dimmed" tt="uppercase">
          {label}
        </Text>
        <Text fz={32} fw={700}>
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
  soon,
}: {
  title: string;
  text: string;
  to: string;
  soon?: string;
}) {
  return (
    <Card withBorder padding="lg">
      <Stack gap="xs">
        <Group justify="space-between">
          <Title order={3}>{title}</Title>
          {soon ? (
            <Badge color="gray" variant="light">
              {soon}
            </Badge>
          ) : null}
        </Group>
        <Text size="sm" c="dimmed">
          {text}
        </Text>
        <Link to={to}>Открыть раздел</Link>
      </Stack>
    </Card>
  );
}

export default function Home() {
  const { user, dashboard } = useLoaderData<typeof loader>();

  return (
    <Stack>
      <div>
        <Title order={1}>Обзор</Title>
        <Text c="dimmed" mt={4}>
          {user.DisplayName || user.UserName}, это каркас DevPlan. Данные
          обновлены {formatDateTime(dashboard.GeneratedAt)}.
        </Text>
      </div>

      <SimpleGrid cols={{ base: 1, sm: 2, lg: 5 }}>
        <Metric
          label="Пользователи"
          value={dashboard.Users}
          hint="Заведены в организации"
        />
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
          label="Unmapped"
          value={dashboard.Unmapped}
          hint="Ветки без стадии"
        />
        <Metric
          label="Агенты онлайн"
          value={dashboard.AgentsOnline}
          hint="Heartbeat за последние 5 минут"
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
          soon="этап 03"
        />
        <Section
          title="Занятость"
          text="Кто онлайн, над чем работает, активное время и ручные отметки."
          to="/workload"
          soon="этап 04"
        />
        <Section
          title="План / факт"
          text="Отклонения по токенам и часам, ETA и health стадии."
          to="/plan-fact"
          soon="этап 05"
        />
      </SimpleGrid>
    </Stack>
  );
}
