import {
  Alert,
  Badge,
  Button,
  Card,
  Grid,
  Group,
  NativeSelect,
  SimpleGrid,
  Stack,
  Table,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { useState } from "react";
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
  type AbsenceType,
  deleteAbsencesById,
  deleteManualTimeById,
  getDevelopersByUserIdWorkload,
  getProjects,
  getStages,
  type ManualTimeCategory,
  patchManualTimeById,
  postAbsences,
  postManualTime,
  type ProjectListItem,
  type StageListItem,
} from "~/api/generated";
import { ROLE_LABELS } from "~/auth/menu";
import { requireUser } from "~/auth/session.server";
import { WorkloadExplainer } from "~/components/WorkloadExplainer";
import { formatDate, formatDateTime, formatNumber } from "~/lib/dates";
import { formText, optionalText } from "~/lib/form";
import {
  ABSENCE_TYPE_COLORS,
  ABSENCE_TYPE_LABELS,
  ABSENCE_TYPE_OPTIONS,
  canViewTeam,
  defaultRange,
  formatMinutes,
  formatPercent,
  loadColor,
  MANUAL_CATEGORY_LABELS,
  MANUAL_CATEGORY_OPTIONS,
  percentValue,
  PRESENCE_COLORS,
  PRESENCE_LABELS,
} from "~/lib/workload";

import type { Route } from "./+types/workload-user";

export function meta() {
  return [{ title: "Карточка сотрудника — DevPlan" }];
}

export async function loader({ params, request, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  const userId = params.userId;
  if (!userId) throw new Response("Не указан сотрудник.", { status: 404 });

  const url = new URL(request.url);
  const fallback = defaultRange();
  const from = url.searchParams.get("from") ?? fallback.from;
  const to = url.searchParams.get("to") ?? fallback.to;
  const client = context.get(apiContext);

  const { data: card, response } = await getDevelopersByUserIdWorkload({
    client,
    path: { userId },
    query: { from, to },
  });
  if (!card)
    throw new Response(
      response?.status === 403
        ? "Карточку другого сотрудника видит только тимлид."
        : "Сотрудник не найден.",
      { status: response?.status ?? 502 },
    );

  const [{ data: projects }, { data: stages }] = await Promise.all([
    getProjects({ client }),
    getStages({ client }),
  ]);

  return {
    user,
    card,
    projects: projects ?? [],
    stages: stages ?? [],
    range: { from, to },
    canManage: canViewTeam(user.Role),
  };
}

type ActionResult = { ok?: string; error?: string };

export async function action({ params, request, context }: Route.ActionArgs) {
  const userId = params.userId;
  if (!userId)
    return data<ActionResult>(
      { error: "Не указан сотрудник." },
      { status: 400 },
    );
  const form = await request.formData();
  const intent = formText(form, "intent");
  const client = context.get(apiContext);

  if (intent === "manual-create") {
    const body = buildManualBody(form, userId);
    if ("error" in body)
      return data<ActionResult>({ error: body.error }, { status: 400 });
    const {
      data: created,
      error,
      response,
    } = await postManualTime({
      client,
      body,
      headers: { "Idempotency-Key": crypto.randomUUID() },
    });
    if (!created)
      return failure(error, response?.status, "Не удалось сохранить отметку.");
    return data<ActionResult>({
      ok: `Отметка на ${formatDate(created.WorkDate)} сохранена.`,
    });
  }

  if (intent === "manual-update") {
    const id = formText(form, "id");
    const body = buildManualUpdateBody(form);
    if ("error" in body)
      return data<ActionResult>({ error: body.error }, { status: 400 });
    const {
      data: updated,
      error,
      response,
    } = await patchManualTimeById({
      client,
      path: { id },
      body,
    });
    if (!updated)
      return failure(error, response?.status, "Не удалось изменить отметку.");
    return data<ActionResult>({ ok: "Отметка изменена." });
  }

  if (intent === "manual-delete") {
    const { error, response } = await deleteManualTimeById({
      client,
      path: { id: formText(form, "id") },
    });
    if (error)
      return failure(error, response?.status, "Не удалось удалить отметку.");
    return data<ActionResult>({ ok: "Отметка удалена." });
  }

  if (intent === "absence-create") {
    const body = buildAbsenceBody(form, userId);
    if ("error" in body)
      return data<ActionResult>({ error: body.error }, { status: 400 });
    const {
      data: created,
      error,
      response,
    } = await postAbsences({
      client,
      body,
    });
    if (!created)
      return failure(
        error,
        response?.status,
        "Не удалось сохранить отсутствие.",
      );
    return data<ActionResult>({
      ok: `Отсутствие ${formatDate(created.FromDate)} — ${formatDate(created.ToDate)} сохранено.`,
    });
  }

  if (intent === "absence-delete") {
    const { error, response } = await deleteAbsencesById({
      client,
      path: { id: formText(form, "id") },
    });
    if (error)
      return failure(error, response?.status, "Не удалось удалить отсутствие.");
    return data<ActionResult>({ ok: "Отсутствие удалено." });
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

function minutesField(form: FormData, name: string): number | "invalid" {
  const raw = optionalText(form, name);
  if (raw === undefined) return "invalid";
  const value = Number(raw);
  return Number.isInteger(value) && value >= 1 && value <= 24 * 60
    ? value
    : "invalid";
}

function categoryValue(form: FormData): ManualTimeCategory | "invalid" {
  const raw = formText(form, "category");
  return MANUAL_CATEGORY_OPTIONS.some((item) => item.value === raw)
    ? (raw as ManualTimeCategory)
    : "invalid";
}

function manualBodyError(form: FormData): string | null {
  if (!optionalText(form, "workDate")) return "Укажите дату.";
  if (!optionalText(form, "projectId")) return "Выберите проект.";
  return null;
}

function buildManualBody(form: FormData, userId: string) {
  const error = manualBodyError(form);
  if (error) return { error };
  const minutes = minutesField(form, "minutes");
  if (minutes === "invalid")
    return { error: "Минуты — целое число от 1 до 1440." };
  const category = categoryValue(form);
  if (category === "invalid") return { error: "Выберите категорию." };

  return {
    UserId: userId,
    WorkDate: formText(form, "workDate"),
    ProjectId: formText(form, "projectId"),
    StageId: optionalText(form, "stageId") ?? null,
    Minutes: minutes,
    Category: category,
    Note: optionalText(form, "note") ?? null,
  };
}

function buildManualUpdateBody(form: FormData) {
  if (!formText(form, "workDate")) return { error: "Укажите дату." };
  const minutes = minutesField(form, "minutes");
  if (minutes === "invalid")
    return { error: "Минуты — целое число от 1 до 1440." };
  const category = categoryValue(form);
  if (category === "invalid") return { error: "Выберите категорию." };

  return {
    WorkDate: formText(form, "workDate"),
    Minutes: minutes,
    Category: category,
    Note: optionalText(form, "note") ?? "",
    ClearStage: false,
    ClearNote: false,
  };
}

function buildAbsenceBody(form: FormData, userId: string) {
  const fromDate = optionalText(form, "fromDate");
  const toDate = optionalText(form, "toDate");
  if (!fromDate || !toDate) return { error: "Укажите начало и конец периода." };
  if (toDate < fromDate) return { error: "Дата окончания раньше даты начала." };
  const type = formText(form, "type");
  if (!ABSENCE_TYPE_OPTIONS.some((item) => item.value === type))
    return { error: "Выберите тип отсутствия." };

  const rawMinutes = optionalText(form, "minutesPerDay");
  let minutesPerDay: number | null = null;
  if (rawMinutes !== undefined) {
    const value = Number(rawMinutes);
    if (!Number.isInteger(value) || value < 1 || value > 24 * 60)
      return { error: "Минуты в день — целое число от 1 до 1440." };
    minutesPerDay = value;
  }

  return {
    UserId: userId,
    FromDate: fromDate,
    ToDate: toDate,
    Type: type as AbsenceType,
    MinutesPerDay: minutesPerDay,
    Note: optionalText(form, "note") ?? null,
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
        <Text fz={24} fw={700} c={color}>
          {value}
        </Text>
        <Text size="xs" c="dimmed">
          {hint}
        </Text>
      </Stack>
    </Card>
  );
}

/** Карточка сотрудника: дневные агрегаты, ручные отметки, отсутствия и сессии. */
export default function WorkloadUser() {
  const { user, card, projects, stages, range, canManage } =
    useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const busy = navigation.state === "submitting";
  const [projectId, setProjectId] = useState(projects[0]?.Id ?? "");
  const projectStages = stages.filter((stage) => stage.ProjectId === projectId);
  const todayLoad = percentValue(card.Today.LoadPercent);
  const periodLoad = percentValue(card.Totals.LoadPercent);
  const today = card.Today.Date;

  return (
    <Stack>
      <div>
        <Group justify="space-between" align="start">
          <div>
            <Group gap="xs">
              <Title order={1}>{card.DisplayName}</Title>
              <Badge variant="light">{ROLE_LABELS[card.Role]}</Badge>
              <Badge color={PRESENCE_COLORS[card.Presence]} variant="light">
                {PRESENCE_LABELS[card.Presence]}
              </Badge>
            </Group>
            <Text size="sm" c="dimmed" mt={4}>
              {card.UserName} · {card.TimeZone} · ёмкость{" "}
              {formatMinutes(card.CapacityMinutesPerDay)} в рабочий день
            </Text>
            {card.Current ? (
              <Text size="sm" mt={4}>
                Сейчас: {card.Current.ProjectName ?? "—"}
                {card.Current.StageTitle
                  ? ` · ${card.Current.StageTitle}`
                  : card.Current.StageKey
                    ? ` · стадия ${card.Current.StageKey}`
                    : ""}
              </Text>
            ) : null}
          </div>
          <Group gap="sm">
            {canManage ? <Link to="/workload">← К команде</Link> : null}
            {card.UserId !== user.Id ? (
              <Link to={`/workload/${user.Id}`}>Моя карточка</Link>
            ) : null}
          </Group>
        </Group>
      </div>

      <WorkloadExplainer />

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
            <Button type="submit" loading={busy}>
              Показать
            </Button>
            <Text size="xs" c="dimmed">
              Период: {range.from} — {range.to}
            </Text>
          </Group>
        </Form>
      </Card>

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

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 5 }}>
        <Metric
          label="Сегодня"
          value={formatPercent(todayLoad)}
          hint={`${formatMinutes(card.Today.BusyMinutes)} из ${formatMinutes(card.Today.CapacityMinutes)}`}
          color={loadColor(todayLoad)}
        />
        <Metric
          label="За период"
          value={formatPercent(periodLoad)}
          hint={`${formatMinutes(card.Totals.BusyMinutes)} из ${formatMinutes(card.Totals.CapacityMinutes)}`}
          color={loadColor(periodLoad)}
        />
        <Metric
          label="ИИ / вручную"
          value={`${formatMinutes(card.Totals.ActiveMinutes)} / ${formatMinutes(card.Totals.ManualMinutes)}`}
          hint={`Доля ИИ ${formatPercent(percentValue(card.Totals.AiSharePercent))}`}
        />
        <Metric
          label="Токены"
          value={formatNumber(card.Totals.TokensTotal)}
          hint={`${String(card.Totals.Sessions)} сессий · ${String(card.Totals.Turns)} ходов`}
        />
        <Metric
          label="Отсутствия"
          value={`${String(card.Totals.AbsentDays)} дн.`}
          hint={`Вычтено ${formatMinutes(card.Totals.AbsenceMinutes)}`}
          color={card.Totals.AbsentDays > 0 ? "blue" : undefined}
        />
      </SimpleGrid>

      <Card withBorder padding="md">
        <Title order={3} mb="xs">
          Дни
        </Title>
        <Table.ScrollContainer minWidth={900}>
          <Table striped verticalSpacing="xs">
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Дата</Table.Th>
                <Table.Th>Активность ИИ</Table.Th>
                <Table.Th>Вручную</Table.Th>
                <Table.Th>Занято</Table.Th>
                <Table.Th>Ёмкость</Table.Th>
                <Table.Th>Загрузка</Table.Th>
                <Table.Th>Токены</Table.Th>
                <Table.Th>Сессии / ходы / коммиты</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {card.Days.map((day) => {
                const load = percentValue(day.LoadPercent);
                return (
                  <Table.Tr key={day.Date}>
                    <Table.Td>
                      {formatDate(day.Date)}
                      {day.IsAbsent ? (
                        <Badge size="xs" ml={6} color="blue" variant="light">
                          {day.AbsenceKind
                            ? ABSENCE_TYPE_LABELS[day.AbsenceKind]
                            : "отсутствие"}
                        </Badge>
                      ) : null}
                    </Table.Td>
                    <Table.Td>{formatMinutes(day.ActiveMinutes)}</Table.Td>
                    <Table.Td>{formatMinutes(day.ManualMinutes)}</Table.Td>
                    <Table.Td>{formatMinutes(day.BusyMinutes)}</Table.Td>
                    <Table.Td>
                      {formatMinutes(day.CapacityMinutes)}
                      {day.AbsenceMinutes > 0 ? (
                        <Text size="xs" c="dimmed">
                          вычтено {formatMinutes(day.AbsenceMinutes)}
                        </Text>
                      ) : null}
                    </Table.Td>
                    <Table.Td>
                      <Badge color={loadColor(load)} variant="light">
                        {formatPercent(load)}
                      </Badge>
                    </Table.Td>
                    <Table.Td>{formatNumber(day.TokensTotal)}</Table.Td>
                    <Table.Td>
                      {day.Sessions} / {day.Turns} / {day.Commits}
                    </Table.Td>
                  </Table.Tr>
                );
              })}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      </Card>

      <Card withBorder padding="md">
        <Group justify="space-between" mb="xs">
          <Title order={3}>Ручные отметки</Title>
          <Text size="xs" c="dimmed">
            Свои отметки можно изменить в течение 7 дней; часы за день — до 1440
            минут.
          </Text>
        </Group>

        <Form method="post">
          <input type="hidden" name="intent" value="manual-create" />
          <Grid align="end" gap="sm">
            <Grid.Col span={{ base: 6, sm: 2 }}>
              <TextInput
                label="Дата"
                type="date"
                name="workDate"
                defaultValue={today}
                required
              />
            </Grid.Col>
            <Grid.Col span={{ base: 6, sm: 3 }}>
              <NativeSelect
                label="Проект"
                name="projectId"
                value={projectId}
                onChange={(event) => {
                  setProjectId(event.currentTarget.value);
                }}
                data={projects.map((project: ProjectListItem) => ({
                  value: project.Id,
                  label: `${project.Name} (${project.Key})`,
                }))}
                required
              />
            </Grid.Col>
            <Grid.Col span={{ base: 6, sm: 3 }}>
              <NativeSelect
                label="Стадия"
                name="stageId"
                data={[
                  { value: "", label: "Без стадии" },
                  ...projectStages.map((stage: StageListItem) => ({
                    value: stage.Id,
                    label: `${stage.Key} · ${stage.Title}`,
                  })),
                ]}
              />
            </Grid.Col>
            <Grid.Col span={{ base: 6, sm: 2 }}>
              <TextInput
                label="Минуты"
                type="number"
                name="minutes"
                min={1}
                max={1440}
                defaultValue={60}
                required
              />
            </Grid.Col>
            <Grid.Col span={{ base: 6, sm: 2 }}>
              <NativeSelect
                label="Категория"
                name="category"
                data={MANUAL_CATEGORY_OPTIONS}
                defaultValue="Meetings"
              />
            </Grid.Col>
            <Grid.Col span={{ base: 12, sm: 6 }}>
              <TextInput label="Комментарий" name="note" />
            </Grid.Col>
            <Grid.Col span={{ base: 12, sm: 2 }}>
              <Button type="submit" loading={busy} fullWidth>
                Добавить
              </Button>
            </Grid.Col>
          </Grid>
        </Form>

        {card.ManualEntries.length === 0 ? (
          <Text c="dimmed" mt="sm">
            Ручных отметок за период нет.
          </Text>
        ) : (
          <Table.ScrollContainer minWidth={1000} mt="md">
            <Table striped verticalSpacing="xs">
              <Table.Thead>
                <Table.Tr>
                  <Table.Th>Дата</Table.Th>
                  <Table.Th>Проект / стадия</Table.Th>
                  <Table.Th>Минуты</Table.Th>
                  <Table.Th>Категория</Table.Th>
                  <Table.Th>Комментарий</Table.Th>
                  <Table.Th>Изменить</Table.Th>
                </Table.Tr>
              </Table.Thead>
              <Table.Tbody>
                {card.ManualEntries.map((entry) => (
                  <Table.Tr key={entry.Id}>
                    <Table.Td>
                      {entry.CanEdit ? (
                        <Form method="post">
                          <input
                            type="hidden"
                            name="intent"
                            value="manual-update"
                          />
                          <input type="hidden" name="id" value={entry.Id} />
                          <input
                            type="hidden"
                            name="category"
                            value={entry.Category}
                          />
                          <input
                            type="hidden"
                            name="note"
                            value={entry.Note ?? ""}
                          />
                          <TextInput
                            type="date"
                            name="workDate"
                            size="xs"
                            defaultValue={entry.WorkDate}
                            required
                          />
                          <Group gap={4} mt={4}>
                            <TextInput
                              type="number"
                              name="minutes"
                              size="xs"
                              min={1}
                              max={1440}
                              defaultValue={entry.Minutes}
                              w={76}
                              required
                            />
                            <Button
                              size="compact-xs"
                              type="submit"
                              loading={busy}
                            >
                              Сохранить
                            </Button>
                          </Group>
                        </Form>
                      ) : (
                        formatDate(entry.WorkDate)
                      )}
                    </Table.Td>
                    <Table.Td>
                      {entry.ProjectName}
                      <Text size="xs" c="dimmed">
                        {entry.StageTitle ?? entry.StageKey ?? "без стадии"}
                      </Text>
                    </Table.Td>
                    <Table.Td>{formatMinutes(entry.Minutes)}</Table.Td>
                    <Table.Td>
                      {entry.CanEdit ? (
                        <Form method="post">
                          <input
                            type="hidden"
                            name="intent"
                            value="manual-update"
                          />
                          <input type="hidden" name="id" value={entry.Id} />
                          <input
                            type="hidden"
                            name="workDate"
                            value={entry.WorkDate}
                          />
                          <input
                            type="hidden"
                            name="minutes"
                            value={entry.Minutes}
                          />
                          <input
                            type="hidden"
                            name="note"
                            value={entry.Note ?? ""}
                          />
                          <NativeSelect
                            name="category"
                            size="xs"
                            data={MANUAL_CATEGORY_OPTIONS}
                            defaultValue={entry.Category}
                          />
                          <Button size="compact-xs" type="submit" mt={4}>
                            Сменить
                          </Button>
                        </Form>
                      ) : (
                        MANUAL_CATEGORY_LABELS[entry.Category]
                      )}
                    </Table.Td>
                    <Table.Td>
                      {entry.CanEdit ? (
                        <Form method="post">
                          <input
                            type="hidden"
                            name="intent"
                            value="manual-update"
                          />
                          <input type="hidden" name="id" value={entry.Id} />
                          <input
                            type="hidden"
                            name="workDate"
                            value={entry.WorkDate}
                          />
                          <input
                            type="hidden"
                            name="minutes"
                            value={entry.Minutes}
                          />
                          <input
                            type="hidden"
                            name="category"
                            value={entry.Category}
                          />
                          <TextInput
                            name="note"
                            size="xs"
                            defaultValue={entry.Note ?? ""}
                          />
                          <Button size="compact-xs" type="submit" mt={4}>
                            Сохранить
                          </Button>
                        </Form>
                      ) : (
                        (entry.Note ?? "—")
                      )}
                    </Table.Td>
                    <Table.Td>
                      {entry.CanEdit ? (
                        <Form method="post">
                          <input
                            type="hidden"
                            name="intent"
                            value="manual-delete"
                          />
                          <input type="hidden" name="id" value={entry.Id} />
                          <Button
                            size="compact-xs"
                            color="red"
                            variant="subtle"
                            type="submit"
                            loading={busy}
                          >
                            Удалить
                          </Button>
                        </Form>
                      ) : (
                        <Text size="xs" c="dimmed">
                          вне окна правки
                        </Text>
                      )}
                    </Table.Td>
                  </Table.Tr>
                ))}
              </Table.Tbody>
            </Table>
          </Table.ScrollContainer>
        )}
      </Card>

      <Card withBorder padding="md">
        <Title order={3} mb="xs">
          Отсутствия
        </Title>
        <Form method="post">
          <input type="hidden" name="intent" value="absence-create" />
          <Grid align="end" gap="sm">
            <Grid.Col span={{ base: 6, sm: 2 }}>
              <TextInput
                label="С"
                type="date"
                name="fromDate"
                defaultValue={today}
                required
              />
            </Grid.Col>
            <Grid.Col span={{ base: 6, sm: 2 }}>
              <TextInput
                label="По"
                type="date"
                name="toDate"
                defaultValue={today}
                required
              />
            </Grid.Col>
            <Grid.Col span={{ base: 6, sm: 2 }}>
              <NativeSelect
                label="Тип"
                name="type"
                data={ABSENCE_TYPE_OPTIONS}
                defaultValue="Vacation"
              />
            </Grid.Col>
            <Grid.Col span={{ base: 6, sm: 2 }}>
              <TextInput
                label="Минут в день"
                type="number"
                name="minutesPerDay"
                min={1}
                max={1440}
                placeholder="полный день"
              />
            </Grid.Col>
            <Grid.Col span={{ base: 12, sm: 3 }}>
              <TextInput label="Комментарий" name="note" />
            </Grid.Col>
            <Grid.Col span={{ base: 12, sm: 1 }}>
              <Button type="submit" loading={busy} fullWidth>
                Добавить
              </Button>
            </Grid.Col>
          </Grid>
        </Form>

        {card.Absences.length === 0 ? (
          <Text c="dimmed" mt="sm">
            Отсутствий за период нет. Пустые минуты в день вычитают полный день.
          </Text>
        ) : (
          <Table.ScrollContainer minWidth={760} mt="md">
            <Table striped verticalSpacing="xs">
              <Table.Thead>
                <Table.Tr>
                  <Table.Th>Период</Table.Th>
                  <Table.Th>Тип</Table.Th>
                  <Table.Th>Минут в день</Table.Th>
                  <Table.Th>Комментарий</Table.Th>
                  <Table.Th />
                </Table.Tr>
              </Table.Thead>
              <Table.Tbody>
                {card.Absences.map((absence) => (
                  <Table.Tr key={absence.Id}>
                    <Table.Td>
                      {formatDate(absence.FromDate)} —{" "}
                      {formatDate(absence.ToDate)}
                    </Table.Td>
                    <Table.Td>
                      <Badge
                        color={ABSENCE_TYPE_COLORS[absence.Type]}
                        variant="light"
                      >
                        {ABSENCE_TYPE_LABELS[absence.Type]}
                      </Badge>
                    </Table.Td>
                    <Table.Td>
                      {absence.MinutesPerDay === null ||
                      absence.MinutesPerDay === undefined
                        ? "полный день"
                        : formatMinutes(absence.MinutesPerDay)}
                    </Table.Td>
                    <Table.Td>{absence.Note ?? "—"}</Table.Td>
                    <Table.Td>
                      {absence.CanEdit ? (
                        <Form method="post">
                          <input
                            type="hidden"
                            name="intent"
                            value="absence-delete"
                          />
                          <input type="hidden" name="id" value={absence.Id} />
                          <Button
                            size="compact-xs"
                            color="red"
                            variant="subtle"
                            type="submit"
                            loading={busy}
                          >
                            Удалить
                          </Button>
                        </Form>
                      ) : null}
                    </Table.Td>
                  </Table.Tr>
                ))}
              </Table.Tbody>
            </Table>
          </Table.ScrollContainer>
        )}
      </Card>

      <Card withBorder padding="md">
        <Title order={3} mb="xs">
          Последние сессии
        </Title>
        {card.RecentSessions.length === 0 ? (
          <Text c="dimmed">Сессий пока нет.</Text>
        ) : (
          <Table.ScrollContainer minWidth={760}>
            <Table striped verticalSpacing="xs">
              <Table.Thead>
                <Table.Tr>
                  <Table.Th>Начало</Table.Th>
                  <Table.Th>Конец</Table.Th>
                  <Table.Th>Проект / стадия</Table.Th>
                  <Table.Th>Активно</Table.Th>
                  <Table.Th>Токены</Table.Th>
                  <Table.Th>Статус</Table.Th>
                </Table.Tr>
              </Table.Thead>
              <Table.Tbody>
                {card.RecentSessions.map((session) => (
                  <Table.Tr key={session.Id}>
                    <Table.Td>{formatDateTime(session.StartedAt)}</Table.Td>
                    <Table.Td>{formatDateTime(session.EndedAt)}</Table.Td>
                    <Table.Td>
                      {session.ProjectName ?? session.ProjectKey ?? "—"}
                      <Text size="xs" c="dimmed">
                        {session.StageTitle ??
                          (session.StageKey
                            ? `стадия ${session.StageKey}`
                            : "без стадии")}
                      </Text>
                    </Table.Td>
                    <Table.Td>{formatMinutes(session.ActiveMinutes)}</Table.Td>
                    <Table.Td>{formatNumber(session.TokensTotal)}</Table.Td>
                    <Table.Td>
                      <Badge
                        color={session.IsFinal ? "green" : "yellow"}
                        variant="light"
                      >
                        {session.IsFinal ? "завершена" : "в работе"}
                      </Badge>
                    </Table.Td>
                  </Table.Tr>
                ))}
              </Table.Tbody>
            </Table>
          </Table.ScrollContainer>
        )}
      </Card>

      <Card withBorder padding="md">
        <Title order={3} mb="xs">
          Стадии в работе
        </Title>
        {card.Stages.length === 0 ? (
          <Text c="dimmed">Активности по стадиям пока нет.</Text>
        ) : (
          <Table.ScrollContainer minWidth={760}>
            <Table striped verticalSpacing="xs">
              <Table.Thead>
                <Table.Tr>
                  <Table.Th>Стадия</Table.Th>
                  <Table.Th>Активно</Table.Th>
                  <Table.Th>Токены</Table.Th>
                  <Table.Th>Ходы</Table.Th>
                  <Table.Th>Последняя активность</Table.Th>
                </Table.Tr>
              </Table.Thead>
              <Table.Tbody>
                {card.Stages.map((stage) => (
                  <Table.Tr key={stage.StageId}>
                    <Table.Td>
                      <Link to={`/stages/${stage.StageId}`}>
                        {stage.StageTitle}
                      </Link>
                      <Text size="xs" c="dimmed">
                        {stage.ProjectName} · стадия {stage.StageKey}
                      </Text>
                    </Table.Td>
                    <Table.Td>{formatMinutes(stage.ActiveMinutes)}</Table.Td>
                    <Table.Td>{formatNumber(stage.TokensTotal)}</Table.Td>
                    <Table.Td>{stage.Turns}</Table.Td>
                    <Table.Td>{formatDateTime(stage.LastActivityAt)}</Table.Td>
                  </Table.Tr>
                ))}
              </Table.Tbody>
            </Table>
          </Table.ScrollContainer>
        )}
      </Card>
    </Stack>
  );
}
