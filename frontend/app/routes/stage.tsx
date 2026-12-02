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
  Progress,
  SimpleGrid,
  Stack,
  Table,
  Text,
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
  type DeveloperListItem,
  type ForecastSnapshotItem,
  getDevelopers,
  getStagesById,
  patchStagesById,
  type PlanFactRow,
  postStagesByIdArchive,
  postStagesByIdStatus,
  postStagesByIdUnarchive,
  type StageDetail,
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
import {
  PLAN_STATUS_COLORS,
  PLAN_STATUS_LABELS,
  progressValue,
  STEP_STATUS_COLORS,
  STEP_STATUS_LABELS,
  TOKENS_BASIS_LABELS,
} from "~/lib/plans";
import {
  canManageStages,
  STAGE_STATUS_COLORS,
  STAGE_STATUS_LABELS,
  STAGE_STATUS_OPTIONS,
} from "~/lib/projects";

import type { Route } from "./+types/stage";

export function meta() {
  return [{ title: "Стадия — DevPlan" }];
}

export async function loader({ params, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  const client = context.get(apiContext);
  const { data: stage, response } = await getStagesById({
    client,
    path: { id: params.id },
  });
  if (!stage)
    throw new Response("Стадия не найдена.", {
      status: response?.status ?? 502,
    });

  let developers: DeveloperListItem[] = [];
  if (canManageStages(user.Role)) {
    const { data: people } = await getDevelopers({ client });
    developers = people ?? [];
  }

  return { user, stage, developers };
}

type ActionResult = { ok?: string; error?: string };

export async function action({ params, request, context }: Route.ActionArgs) {
  const stageId = params.id;
  if (!stageId)
    return data<ActionResult>({ error: "Не указана стадия." }, { status: 400 });
  const form = await request.formData();
  const intent = formText(form, "intent");
  const client = context.get(apiContext);

  if (intent === "status") {
    const status = formText(form, "status");
    if (!STAGE_STATUS_OPTIONS.some((option) => option.value === status))
      return data<ActionResult>(
        { error: "Недопустимый статус." },
        { status: 400 },
      );
    const {
      data: updated,
      error,
      response,
    } = await postStagesByIdStatus({
      client,
      path: { id: stageId },
      body: {
        Status: status as (typeof STAGE_STATUS_OPTIONS)[number]["value"],
        Reason: formText(form, "reason").trim(),
      },
    });
    if (!updated)
      return failure(error, response?.status, "Не удалось сменить статус.");
    return data<ActionResult>({
      ok: `Статус: ${STAGE_STATUS_LABELS[updated.Status]}.`,
    });
  }

  if (intent === "update") {
    const {
      data: updated,
      error,
      response,
    } = await patchStagesById({
      client,
      path: { id: stageId },
      body: {
        Title: formText(form, "title").trim(),
        Branch: optionalText(form, "branch") ?? null,
        ClearBranch: formBool(form, "clearBranch"),
        OwnerId: optionalText(form, "ownerId") ?? null,
        ClearOwner: formBool(form, "clearOwner"),
        PlannedStart: optionalText(form, "plannedStart") ?? null,
        PlannedEnd: optionalText(form, "plannedEnd") ?? null,
        ClearDates: formBool(form, "clearDates"),
      },
    });
    if (!updated)
      return failure(error, response?.status, "Не удалось изменить стадию.");
    return data<ActionResult>({ ok: "Стадия обновлена." });
  }

  if (intent === "archive" || intent === "unarchive") {
    if (intent === "archive") {
      const { error, response } = await postStagesByIdArchive({
        client,
        path: { id: stageId },
        body: { Reason: formText(form, "reason").trim() },
      });
      if (!response?.ok)
        return failure(
          error,
          response?.status,
          "Не удалось архивировать стадию.",
        );
      return data<ActionResult>({ ok: "Стадия в архиве. Факты сохранены." });
    }

    const { error, response } = await postStagesByIdUnarchive({
      client,
      path: { id: stageId },
    });
    if (!response?.ok)
      return failure(error, response?.status, "Не удалось вернуть стадию.");
    return data<ActionResult>({ ok: "Стадия возвращена из архива." });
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

/** Карточка стадии: факты harness, коммиты, участники, история статусов и план-заглушка. */
export default function Stage() {
  const { user, stage, developers } = useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const busy = navigation.state === "submitting";
  const canEdit = canManageStages(user.Role);
  const facts = stage.Facts;

  return (
    <Stack>
      <div>
        <Group gap="xs">
          <Title order={1}>{stage.Title}</Title>
          <Badge color={STAGE_STATUS_COLORS[stage.Status]} variant="light">
            {STAGE_STATUS_LABELS[stage.Status]}
          </Badge>
        </Group>
        <Group gap="sm" mt={4}>
          <Link to={`/projects/${stage.ProjectId}`}>
            {stage.ProjectName} ({stage.ProjectKey})
          </Link>
          <Code>{stage.Key}</Code>
          <Text size="sm" c="dimmed">
            ветка: {stage.Branch ?? "—"}
          </Text>
          <Text size="sm" c="dimmed">
            ответственный: {stage.OwnerName ?? "не указан"}
          </Text>
        </Group>
        <Group gap="sm" mt={4}>
          <Text size="sm" c="dimmed">
            план: {stage.PlannedStart ? formatDate(stage.PlannedStart) : "—"} →{" "}
            {stage.PlannedEnd ? formatDate(stage.PlannedEnd) : "—"}
          </Text>
          <Text size="sm" c="dimmed">
            факт: {stage.ActualStart ? formatDateTime(stage.ActualStart) : "—"}{" "}
            → {stage.ActualEnd ? formatDateTime(stage.ActualEnd) : "—"}
          </Text>
        </Group>
      </div>

      {stage.ArchivedAt ? (
        <Alert color="gray" title="Стадия в архиве">
          <Stack gap="xs">
            <Text>
              {stage.ArchiveReason ?? "Причина не указана"}. Архивирована{" "}
              {formatDateTime(stage.ArchivedAt)}.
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
          {result.ok}
        </Alert>
      ) : null}

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 6 }}>
        <Fact label="Сессии" value={facts.Sessions} />
        <Fact label="Ходы" value={facts.Turns} />
        <Fact
          label="Активное время"
          value={formatDuration(facts.ActiveSeconds)}
        />
        <Fact label="Ожидание" value={formatDuration(facts.WaitSeconds)} />
        <Fact label="Перерывы" value={formatDuration(facts.BreakSeconds)} />
        <Fact label="Токены" value={formatNumber(facts.TokensTotal)} />
        <Fact label="Input" value={formatNumber(facts.TokensInput)} />
        <Fact label="Output" value={formatNumber(facts.TokensOutput)} />
        <Fact
          label="Cache"
          value={formatNumber(
            facts.TokensCacheCreation + facts.TokensCacheRead,
          )}
        />
        <Fact label="Коммиты" value={facts.Commits} />
        <Fact
          label="Последняя активность"
          value={
            facts.LastActivityAt ? formatDateTime(facts.LastActivityAt) : "—"
          }
        />
      </SimpleGrid>

      <Card withBorder padding="lg">
        <Stack>
          <Title order={3}>Модели</Title>
          <Text size="sm" c="dimmed">
            Токены по каждой модели, которая работала на стадии.
          </Text>
          <ModelUsageTable models={stage.Models} />
        </Stack>
      </Card>

      <SimpleGrid cols={{ base: 1, lg: 2 }}>
        <Card withBorder padding="lg">
          <Stack>
            <Group justify="space-between">
              <Title order={3}>План</Title>
              <Link to={`/plans/${stage.Id}`}>
                {stage.ActivePlan
                  ? "Открыть план"
                  : canEdit
                    ? "Создать план"
                    : "Открыть"}
              </Link>
            </Group>
            <PlanOverview stage={stage} />
          </Stack>
        </Card>

        <Card withBorder padding="lg">
          <Stack>
            <Title order={3}>Участники</Title>
            {stage.Participants.length === 0 ? (
              <Text c="dimmed">Активности по стадии пока нет.</Text>
            ) : (
              <Stack gap={4}>
                {stage.Participants.map((participant) => (
                  <Text key={participant.UserId}>
                    {participant.DisplayName || participant.UserName}
                  </Text>
                ))}
              </Stack>
            )}
          </Stack>
        </Card>
      </SimpleGrid>

      <Card withBorder padding="lg">
        <Stack>
          <Group justify="space-between">
            <Title order={3}>План / факт</Title>
            {canViewPlanFact(user.Role) ? (
              <Link to={`/plan-fact?projectId=${stage.ProjectId}`}>
                Открыть таблицу
              </Link>
            ) : null}
          </Group>
          <StagePlanFact
            planFact={stage.PlanFact ?? null}
            history={stage.ForecastHistory}
          />
        </Stack>
      </Card>

      <Card withBorder padding="lg">
        <Stack>
          <Title order={3}>Коммиты стадии</Title>
          <CommitTable commits={stage.Commits} />
        </Stack>
      </Card>

      <Card withBorder padding="lg">
        <Stack>
          <Title order={3}>История статусов</Title>
          <Table.ScrollContainer minWidth={640}>
            <Table verticalSpacing="xs">
              <Table.Thead>
                <Table.Tr>
                  <Table.Th>Когда</Table.Th>
                  <Table.Th>Было</Table.Th>
                  <Table.Th>Стало</Table.Th>
                  <Table.Th>Кто</Table.Th>
                  <Table.Th>Причина</Table.Th>
                </Table.Tr>
              </Table.Thead>
              <Table.Tbody>
                {stage.History.map((item) => (
                  <Table.Tr key={item.Id}>
                    <Table.Td>{formatDateTime(item.ChangedAt)}</Table.Td>
                    <Table.Td>
                      {item.FromStatus
                        ? STAGE_STATUS_LABELS[item.FromStatus]
                        : "—"}
                    </Table.Td>
                    <Table.Td>{STAGE_STATUS_LABELS[item.ToStatus]}</Table.Td>
                    <Table.Td>{item.ChangedByName ?? "система"}</Table.Td>
                    <Table.Td>{item.Reason}</Table.Td>
                  </Table.Tr>
                ))}
              </Table.Tbody>
            </Table>
          </Table.ScrollContainer>
        </Stack>
      </Card>

      {canEdit && !stage.ArchivedAt ? (
        <SimpleGrid cols={{ base: 1, lg: 2 }}>
          <Card withBorder padding="lg">
            <Form method="post" key={`status-${stage.Status}`}>
              <input type="hidden" name="intent" value="status" />
              <Stack>
                <Title order={3}>Сменить статус</Title>
                <NativeSelect
                  name="status"
                  label="Новый статус"
                  defaultValue={
                    STAGE_STATUS_OPTIONS.find(
                      (option) => option.value !== stage.Status,
                    )?.value
                  }
                  data={STAGE_STATUS_OPTIONS.filter(
                    (option) => option.value !== stage.Status,
                  )}
                />
                <TextInput
                  name="reason"
                  label="Причина"
                  description="Обязательна: попадает в историю"
                  required
                />
                <Group>
                  <Button type="submit" loading={busy}>
                    Сменить статус
                  </Button>
                </Group>
              </Stack>
            </Form>
          </Card>

          <Card withBorder padding="lg">
            <Form method="post" key={`edit-${stage.UpdatedAt}`}>
              <input type="hidden" name="intent" value="update" />
              <Stack>
                <Title order={3}>Изменить стадию</Title>
                <TextInput
                  name="title"
                  label="Название"
                  defaultValue={stage.Title}
                  required
                />
                <TextInput
                  name="branch"
                  label="Ветка"
                  defaultValue={stage.Branch ?? ""}
                />
                <NativeSelect
                  name="ownerId"
                  label="Ответственный"
                  defaultValue={stage.OwnerId ?? ""}
                  data={[
                    { value: "", label: "— не указан —" },
                    ...developers.map((person) => ({
                      value: person.Id,
                      label: `${person.DisplayName} (${person.UserName})`,
                    })),
                  ]}
                />
                <SimpleGrid cols={{ base: 1, sm: 2 }}>
                  <TextInput
                    name="plannedStart"
                    label="Плановое начало"
                    type="date"
                    defaultValue={stage.PlannedStart ?? ""}
                  />
                  <TextInput
                    name="plannedEnd"
                    label="Плановый срок"
                    type="date"
                    defaultValue={stage.PlannedEnd ?? ""}
                  />
                </SimpleGrid>
                <Group gap="lg">
                  <Checkbox name="clearBranch" label="Очистить ветку" />
                  <Checkbox name="clearOwner" label="Без ответственного" />
                  <Checkbox name="clearDates" label="Очистить даты" />
                </Group>
                <Group>
                  <Button type="submit" loading={busy}>
                    Сохранить
                  </Button>
                </Group>
              </Stack>
            </Form>
          </Card>

          <Card withBorder padding="lg">
            <Form method="post">
              <input type="hidden" name="intent" value="archive" />
              <Stack>
                <Title order={3}>Архив</Title>
                <Text size="sm" c="dimmed">
                  Стадия скроется из активного списка; факты и история
                  останутся.
                </Text>
                <TextInput
                  name="reason"
                  label="Причина"
                  placeholder="Стадия отменена"
                  required
                />
                <Group>
                  <Button
                    type="submit"
                    color="red"
                    variant="light"
                    loading={busy}
                  >
                    Архивировать стадию
                  </Button>
                </Group>
              </Stack>
            </Form>
          </Card>
        </SimpleGrid>
      ) : null}

      {!canEdit ? (
        <Alert color="blue" variant="light">
          Изменять стадию может тимлид, руководитель или администратор. Факты
          доступны всем участникам.
        </Alert>
      ) : null}

      <Divider />
      <Text size="sm" c="dimmed">
        Создана {formatDateTime(stage.CreatedAt)}; обновлена{" "}
        {formatDateTime(stage.UpdatedAt)}.
      </Text>
    </Stack>
  );
}

function StagePlanFact({
  planFact,
  history,
}: {
  planFact: PlanFactRow | null;
  history: ForecastSnapshotItem[];
}) {
  if (!planFact) {
    return (
      <Stack>
        <Text c="dimmed">
          План / факт пока недоступен: утвердите план стадии, чтобы рассчитать
          отклонения, ETA и health.
        </Text>
        <ForecastHistory history={history} />
      </Stack>
    );
  }

  const {
    Plan: plan,
    Actual: actual,
    Variance: variance,
    Forecast: forecast,
  } = planFact;
  if (!plan.HasPlan) {
    return (
      <Stack>
        <Text c="dimmed">
          Утверждённого плана нет: план / факт и ETA не рассчитываются. Создайте
          черновик, заполните шаги и утвердите его.
        </Text>
        <ForecastHistory history={history} />
      </Stack>
    );
  }

  const progress = percentValue(plan.ProgressPercent);
  const eta = forecast.BeyondHorizon
    ? "> 1 года"
    : forecast.EtaDate
      ? formatDate(forecast.EtaDate)
      : "нет данных";

  return (
    <Stack>
      <Group gap="xs" wrap="wrap">
        <Badge color={HEALTH_COLORS[forecast.Health]} variant="light">
          {HEALTH_LABELS[forecast.Health]}
        </Badge>
        <Badge color={DEVIATION_COLORS[variance.Deviation]} variant="light">
          {DEVIATION_LABELS[variance.Deviation]}
        </Badge>
        <Badge color={CONFIDENCE_COLORS[forecast.Confidence]} variant="light">
          уверенность: {CONFIDENCE_LABELS[forecast.Confidence]}
        </Badge>
        <Text size="sm" c="dimmed">
          базовый план v{plan.Version}
          {plan.PlannedTokensBasis
            ? ` · ${TOKENS_BASIS_LABELS[plan.PlannedTokensBasis]}`
            : ""}
          {plan.DueDate ? ` · срок ${formatDate(plan.DueDate)}` : ""}
        </Text>
      </Group>

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 4 }}>
        <Fact
          label="Прогресс"
          value={
            progress === null ? (
              "нет данных"
            ) : (
              <Stack gap={2}>
                <Progress value={progress} size="sm" />
                <Text size="xs" c="dimmed">
                  {formatPercent(plan.ProgressPercent)} · шаги{" "}
                  {plan.CompletedSteps} / {plan.TotalSteps}
                </Text>
              </Stack>
            )
          }
        />
        <Fact
          label="Токены"
          value={
            <Stack gap={2}>
              <Text>
                {formatTokens(actual.TokensInPlanBasis)} /{" "}
                {formatTokens(plan.PlannedTokens)}
              </Text>
              <Text size="xs" c="dimmed">
                {formatPercent(variance.TokensPercent)} плана ·{" "}
                {formatSignedTokens(variance.Tokens)}
              </Text>
            </Stack>
          }
        />
        <Fact
          label="Активные часы"
          value={
            <Stack gap={2}>
              <Text>
                {formatHours(actual.ActiveHours)} /{" "}
                {formatHours(plan.PlannedActiveHours)}
              </Text>
              <Text size="xs" c="dimmed">
                {formatSignedHours(variance.ActiveHours)}
              </Text>
            </Stack>
          }
        />
        <Fact
          label="Человеко-часы"
          value={
            <Stack gap={2}>
              <Text>
                {formatHours(actual.PeopleHours)} /{" "}
                {formatHours(plan.PlannedPeopleHours)}
              </Text>
              <Text size="xs" c="dimmed">
                {formatSignedHours(variance.PeopleHours)}
              </Text>
            </Stack>
          }
        />
        <Fact
          label="Календарь"
          value={
            <Stack gap={2}>
              <Text>
                {actual.ActualCalendarDays ?? "—"} /{" "}
                {plan.PlannedCalendarDays ?? "—"} дн.
              </Text>
              <Text size="xs" c="dimmed">
                {formatSignedDays(variance.CalendarDays)}
              </Text>
            </Stack>
          }
        />
        <Fact
          label="ETA"
          value={
            <Stack gap={2}>
              <Text>{eta}</Text>
              <Text size="xs" c="dimmed">
                метод: {FORECAST_METHOD_LABELS[forecast.Method]}
              </Text>
            </Stack>
          }
        />
        <Fact
          label="Осталось"
          value={
            <Stack gap={2}>
              <Text>
                {forecast.RemainingSteps ?? "—"} шагов ·{" "}
                {formatTokens(forecast.RemainingTokens)} токенов
              </Text>
              <Text size="xs" c="dimmed">
                скорость: {formatVelocity(forecast.Method, forecast.Velocity)}
              </Text>
            </Stack>
          }
        />
        <Fact
          label="Активность"
          value={
            <Stack gap={2}>
              <Text>{forecast.ActiveDays14} активных дней за 14</Text>
              <Text size="xs" c="dimmed">
                вариативность токенов:{" "}
                {forecast.TokenVariation
                  ? Number(forecast.TokenVariation).toFixed(2).replace(".", ",")
                  : "—"}
              </Text>
            </Stack>
          }
        />
      </SimpleGrid>

      <Text size="sm" c="dimmed">
        {forecast.Explanation}
      </Text>

      <ForecastHistory history={history} />
    </Stack>
  );
}

function ForecastHistory({ history }: { history: ForecastSnapshotItem[] }) {
  if (history.length === 0) {
    return (
      <Text size="xs" c="dimmed">
        Снимков прогноза пока нет: они появятся после первого расчёта.
      </Text>
    );
  }

  return (
    <Stack gap="xs">
      <Title order={4}>История прогноза</Title>
      <Table.ScrollContainer minWidth={720}>
        <Table verticalSpacing="xs">
          <Table.Thead>
            <Table.Tr>
              <Table.Th>Дата</Table.Th>
              <Table.Th>Метод</Table.Th>
              <Table.Th>ETA</Table.Th>
              <Table.Th>Health</Table.Th>
              <Table.Th>Уверенность</Table.Th>
              <Table.Th>Осталось</Table.Th>
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {history.map((snapshot) => (
              <Table.Tr key={snapshot.Id}>
                <Table.Td>{formatDate(snapshot.SnapshotDate)}</Table.Td>
                <Table.Td>{FORECAST_METHOD_LABELS[snapshot.Method]}</Table.Td>
                <Table.Td>
                  {snapshot.BeyondHorizon
                    ? "> 1 года"
                    : snapshot.EtaDate
                      ? formatDate(snapshot.EtaDate)
                      : "—"}
                </Table.Td>
                <Table.Td>
                  <Badge color={HEALTH_COLORS[snapshot.Health]} variant="light">
                    {HEALTH_LABELS[snapshot.Health]}
                  </Badge>
                </Table.Td>
                <Table.Td>{CONFIDENCE_LABELS[snapshot.Confidence]}</Table.Td>
                <Table.Td>
                  {snapshot.RemainingSteps ?? "—"} шагов ·{" "}
                  {formatTokens(snapshot.RemainingTokens)} токенов
                </Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      </Table.ScrollContainer>
    </Stack>
  );
}

function PlanOverview({ stage }: { stage: StageDetail }) {
  const active = stage.ActivePlan;
  const latest = stage.LatestPlan;
  if (!active) {
    if (latest) {
      return (
        <Stack gap="xs">
          <Group gap="xs">
            <Badge color={PLAN_STATUS_COLORS[latest.Status]} variant="light">
              v{latest.Version} · {PLAN_STATUS_LABELS[latest.Status]}
            </Badge>
          </Group>
          <Text size="sm" c="dimmed">
            Активной версии ещё нет: план нужно утвердить.
          </Text>
          <Link to={`/plans/${stage.Id}?plan=${latest.Id}`}>
            Открыть черновик
          </Link>
        </Stack>
      );
    }
    return (
      <Text c="dimmed">
        План не задан: создайте черновик, заполните шаги и утвердите его.
      </Text>
    );
  }

  const percent = progressValue(active.ProgressPercent);
  return (
    <Stack gap="sm">
      <Group gap="xs">
        <Badge color={PLAN_STATUS_COLORS[active.Status]} variant="light">
          v{active.Version} · {PLAN_STATUS_LABELS[active.Status]}
        </Badge>
        {active.IsBaseline ? (
          <Badge color="teal" variant="outline">
            базовый
          </Badge>
        ) : null}
        {active.DueDate ? (
          <Text size="sm" c="dimmed">
            срок: {formatDate(active.DueDate)}
          </Text>
        ) : null}
      </Group>
      <SimpleGrid cols={{ base: 2, sm: 3 }}>
        <Fact
          label="Шаги"
          value={`${String(active.CompletedSteps)} / ${String(active.TotalSteps)}`}
        />
        <Fact
          label="Прогресс"
          value={
            percent === null ? (
              "нет данных"
            ) : (
              <Stack gap={2}>
                <Progress value={percent} size="sm" />
                <Text size="xs" c="dimmed">
                  {percent.toFixed(0)} %
                </Text>
              </Stack>
            )
          }
        />
        <Fact
          label="Токены"
          value={
            active.PlannedTokens === null || active.PlannedTokens === undefined
              ? "—"
              : formatNumber(active.PlannedTokens)
          }
        />
        <Fact label="Активные часы" value={active.PlannedActiveHours ?? "—"} />
        <Fact label="Человеко-часы" value={active.PlannedPeopleHours ?? "—"} />
        <Fact
          label="Календарные дни"
          value={active.PlannedCalendarDays ?? "—"}
        />
      </SimpleGrid>
      {active.Steps.length > 0 ? (
        <Table verticalSpacing="xs">
          <Table.Thead>
            <Table.Tr>
              <Table.Th>Шаг</Table.Th>
              <Table.Th>Ответственный</Table.Th>
              <Table.Th>Статус</Table.Th>
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {active.Steps.map((step) => (
              <Table.Tr key={step.Id}>
                <Table.Td>{step.Title}</Table.Td>
                <Table.Td>{step.AssigneeName ?? "—"}</Table.Td>
                <Table.Td>
                  <Badge
                    color={STEP_STATUS_COLORS[step.Status]}
                    variant="light"
                  >
                    {STEP_STATUS_LABELS[step.Status]}
                  </Badge>
                </Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      ) : (
        <Text size="sm" c="dimmed">
          В активном плане нет шагов.
        </Text>
      )}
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
