import {
  Badge,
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

import { apiContext } from "~/api/api.server";
import { getStages, type StageListItem } from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDate, formatNumber } from "~/lib/dates";
import {
  PLAN_STATUS_COLORS,
  PLAN_STATUS_LABELS,
  progressValue,
} from "~/lib/plans";
import { STAGE_STATUS_COLORS, STAGE_STATUS_LABELS } from "~/lib/projects";

import type { Route } from "./+types/plans";

export function meta() {
  return [{ title: "Планы — DevPlan" }];
}

export async function loader({ context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  const client = context.get(apiContext);
  const { data } = await getStages({ client });
  return { user, stages: data ?? [] };
}

/** Планы: активные и последние версии по всем стадиям, прогресс по шагам. */
export default function Plans() {
  const { stages } = useLoaderData<typeof loader>();
  const withPlan = stages.filter((stage) => stage.ActivePlan);
  const draftOnly = stages.filter(
    (stage) => !stage.ActivePlan && stage.LatestPlan,
  );
  const totalSteps = withPlan.reduce(
    (sum, stage) => sum + (stage.ActivePlan?.TotalSteps ?? 0),
    0,
  );
  const completedSteps = withPlan.reduce(
    (sum, stage) => sum + (stage.ActivePlan?.CompletedSteps ?? 0),
    0,
  );
  const progress =
    totalSteps === 0 ? null : (completedSteps / totalSteps) * 100;

  return (
    <Stack>
      <div>
        <Title order={1}>Планы</Title>
        <Text c="dimmed" mt={4}>
          Версии плана стадии: сроки, оценки токенов и часов, шаги и базовый
          план. У стадии один активный план; изменения оформляются новой
          версией.
        </Text>
      </div>

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 5 }}>
        <Fact label="Стадий" value={stages.length} />
        <Fact label="С активным планом" value={withPlan.length} />
        <Fact label="Только черновик" value={draftOnly.length} />
        <Fact
          label="Шагов"
          value={`${String(completedSteps)} / ${String(totalSteps)}`}
        />
        <Fact
          label="Прогресс"
          value={progress === null ? "нет данных" : `${progress.toFixed(0)} %`}
        />
      </SimpleGrid>

      {stages.length === 0 ? (
        <Card withBorder padding="lg">
          <Text c="dimmed">
            Стадий пока нет. Создайте проект и стадию, затем вернитесь на этот
            экран, чтобы завести план.
          </Text>
        </Card>
      ) : (
        <Table.ScrollContainer minWidth={960}>
          <Table striped highlightOnHover verticalSpacing="sm">
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Проект</Table.Th>
                <Table.Th>Стадия</Table.Th>
                <Table.Th>Статус</Table.Th>
                <Table.Th>План</Table.Th>
                <Table.Th>Срок</Table.Th>
                <Table.Th>Шаги</Table.Th>
                <Table.Th>Прогресс</Table.Th>
                <Table.Th>Ответственный</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {stages.map((stage) => (
                <StageRow key={stage.Id} stage={stage} />
              ))}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      )}
    </Stack>
  );
}

function StageRow({ stage }: { stage: StageListItem }) {
  const plan = stage.ActivePlan ?? stage.LatestPlan;
  const percent = progressValue(plan?.ProgressPercent);

  return (
    <Table.Tr>
      <Table.Td>
        <Link to={`/projects/${stage.ProjectId}`}>{stage.ProjectName}</Link>
        <Text size="xs" c="dimmed">
          {stage.ProjectKey}
        </Text>
      </Table.Td>
      <Table.Td>
        <Link to={`/plans/${stage.Id}`}>{stage.Title}</Link>
        <Text size="xs" c="dimmed">
          {stage.Key}
        </Text>
      </Table.Td>
      <Table.Td>
        <Badge color={STAGE_STATUS_COLORS[stage.Status]} variant="light">
          {STAGE_STATUS_LABELS[stage.Status]}
        </Badge>
      </Table.Td>
      <Table.Td>
        {plan ? (
          <Group gap={6}>
            <Badge color={PLAN_STATUS_COLORS[plan.Status]} variant="light">
              v{plan.Version} · {PLAN_STATUS_LABELS[plan.Status]}
            </Badge>
            {plan.IsBaseline ? (
              <Badge color="teal" variant="outline">
                базовый
              </Badge>
            ) : null}
          </Group>
        ) : (
          <Text size="sm" c="dimmed">
            не задан
          </Text>
        )}
      </Table.Td>
      <Table.Td>{plan?.DueDate ? formatDate(plan.DueDate) : "—"}</Table.Td>
      <Table.Td>
        {plan
          ? `${String(plan.CompletedSteps)} / ${String(plan.TotalSteps)}`
          : "—"}
      </Table.Td>
      <Table.Td>
        {percent === null ? (
          <Text size="sm" c="dimmed">
            нет данных
          </Text>
        ) : (
          <Stack gap={2} w={120}>
            <Progress value={percent} size="sm" />
            <Text size="xs" c="dimmed">
              {percent.toFixed(0)} %
            </Text>
          </Stack>
        )}
      </Table.Td>
      <Table.Td>{stage.OwnerName ?? "—"}</Table.Td>
    </Table.Tr>
  );
}

function Fact({ label, value }: { label: string; value: React.ReactNode }) {
  return (
    <Card withBorder padding="sm">
      <Text size="xs" c="dimmed" tt="uppercase">
        {label}
      </Text>
      <Text fw={600}>
        {typeof value === "number" ? formatNumber(value) : value}
      </Text>
    </Card>
  );
}
