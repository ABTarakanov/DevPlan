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
  Textarea,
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
  useSearchParams,
} from "react-router";

import { apiContext, formProblem, problemMessage } from "~/api/api.server";
import {
  type CreateStagePlanRequest,
  type DeveloperListItem,
  getDevelopers,
  getStages,
  getStagesById,
  getStagesByStageIdPlans,
  patchStepsByStepId,
  postPlansByPlanIdActivate,
  postStagesByStageIdPlans,
  putPlansByPlanId,
  type StageListItem,
  type StagePlanDetail,
  type StageStepInput,
  type UpdateStagePlanRequest,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formatDate, formatDateTime, formatNumber } from "~/lib/dates";
import { formText, optionalText } from "~/lib/form";
import {
  canManagePlans,
  PLAN_STATUS_COLORS,
  PLAN_STATUS_LABELS,
  progressValue,
  STEP_STATUS_COLORS,
  STEP_STATUS_LABELS,
  STEP_STATUS_OPTIONS,
  TOKENS_BASIS_LABELS,
} from "~/lib/plans";
import { STAGE_STATUS_COLORS, STAGE_STATUS_LABELS } from "~/lib/projects";

import type { Route } from "./+types/plan";

export function meta() {
  return [{ title: "План стадии — DevPlan" }];
}

export async function loader({ params, context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  const client = context.get(apiContext);
  const { data: stage, response } = await getStagesById({
    client,
    path: { id: params.stageId },
  });
  if (!stage)
    throw new Response("Стадия не найдена.", {
      status: response?.status ?? 502,
    });

  const [{ data: plans }, { data: projectStages }] = await Promise.all([
    getStagesByStageIdPlans({
      client,
      path: { stageId: stage.Id },
    }),
    getStages({ client, query: { projectId: stage.ProjectId } }),
  ]);

  let developers: DeveloperListItem[] = [];
  if (canManagePlans(user.Role)) {
    const { data: people } = await getDevelopers({ client });
    developers = people ?? [];
  }

  return {
    user,
    stage,
    plans: plans ?? [],
    projectStages: projectStages ?? [],
    developers,
  };
}

type ActionResult = {
  ok?: string;
  error?: string;
  errors?: Partial<Record<string, string>>;
};

export async function action({ params, request, context }: Route.ActionArgs) {
  const stageId = params.stageId;
  if (!stageId)
    return data<ActionResult>({ error: "Не указана стадия." }, { status: 400 });
  const form = await request.formData();
  const intent = formText(form, "intent");
  const client = context.get(apiContext);

  if (intent === "create" || intent === "update") {
    const body = buildPlanBody(form);
    if ("error" in body)
      return data<ActionResult>({ error: body.error }, { status: 400 });

    if (intent === "update") {
      const planId = formText(form, "planId");
      if (!planId)
        return data<ActionResult>(
          { error: "Не указан план." },
          { status: 400 },
        );
      const {
        data: updated,
        error,
        response,
      } = await putPlansByPlanId({ client, path: { planId }, body });
      if (!updated) {
        const problem = formProblem(error, "Не удалось сохранить черновик.");
        return data<ActionResult>(
          { error: problem.error, errors: problem.errors },
          { status: response?.status ?? 502 },
        );
      }
      return data<ActionResult>({
        ok: `Черновик версии ${String(updated.Version)} сохранён.`,
      });
    }

    const {
      data: created,
      error,
      response,
    } = await postStagesByStageIdPlans({
      client,
      path: { stageId },
      body,
      headers: { "Idempotency-Key": crypto.randomUUID() },
    });
    if (!created) {
      const problem = formProblem(error, "Не удалось создать черновик.");
      return data<ActionResult>(
        { error: problem.error, errors: problem.errors },
        { status: response?.status ?? 502 },
      );
    }
    return data<ActionResult>({
      ok: `Черновик версии ${String(created.Version)} создан.`,
    });
  }

  if (intent === "copy") {
    const sourcePlanId = optionalText(form, "sourcePlanId");
    if (!sourcePlanId)
      return data<ActionResult>(
        { error: "Выберите план-источник." },
        { status: 400 },
      );
    const {
      data: created,
      error,
      response,
    } = await postStagesByStageIdPlans({
      client,
      path: { stageId },
      body: { PlannedTokensBasis: "Total", SourcePlanId: sourcePlanId },
      headers: { "Idempotency-Key": crypto.randomUUID() },
    });
    if (!created) {
      const problem = formProblem(error, "Не удалось скопировать план.");
      return data<ActionResult>(
        { error: problem.error, errors: problem.errors },
        { status: response?.status ?? 502 },
      );
    }
    return data<ActionResult>({
      ok: `Создана версия ${String(created.Version)} из плана-источника.`,
    });
  }

  if (intent === "activate") {
    const planId = formText(form, "planId");
    if (!planId)
      return data<ActionResult>({ error: "Не указан план." }, { status: 400 });
    const {
      data: activated,
      error,
      response,
    } = await postPlansByPlanIdActivate({
      client,
      path: { planId },
      body: { Reason: optionalText(form, "reason") ?? null },
    });
    if (!activated)
      return failure(error, response?.status, "Не удалось утвердить план.");
    return data<ActionResult>({
      ok: `Версия ${String(activated.Version)} утверждена.`,
    });
  }

  if (intent === "step") {
    const stepId = formText(form, "stepId");
    const status = formText(form, "status");
    if (!stepId || !STEP_STATUS_OPTIONS.some((item) => item.value === status))
      return data<ActionResult>(
        { error: "Недопустимый статус шага." },
        { status: 400 },
      );
    const {
      data: updated,
      error,
      response,
    } = await patchStepsByStepId({
      client,
      path: { stepId },
      body: { Status: status as (typeof STEP_STATUS_OPTIONS)[number]["value"] },
    });
    if (!updated)
      return failure(error, response?.status, "Не удалось изменить шаг.");
    return data<ActionResult>({ ok: "Статус шага обновлён." });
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

type NumberField = number | null | "invalid";

function numberField(form: FormData, name: string): NumberField {
  const raw = optionalText(form, name);
  if (raw === undefined) return null;
  const value = Number(raw.replace(",", "."));
  return Number.isFinite(value) ? value : "invalid";
}

/** Десятичные значения контракта — строкой: `12.50`, без потери точности. */
function decimal(value: NumberField): string | null {
  return typeof value === "number" ? value.toFixed(2) : null;
}

function tokensBasis(
  form: FormData,
): CreateStagePlanRequest["PlannedTokensBasis"] {
  return formText(form, "plannedTokensBasis") === "Io" ? "Io" : "Total";
}

function collectSteps(form: FormData): StageStepInput[] | "invalid" {
  const titles = form.getAll("stepTitle");
  const tokens = form.getAll("stepTokens");
  const hours = form.getAll("stepHours");
  const assignees = form.getAll("stepAssignee");
  const steps: StageStepInput[] = [];

  for (const [index, rawTitle] of titles.entries()) {
    const title = typeof rawTitle === "string" ? rawTitle.trim() : "";
    if (!title) continue;
    const estimateTokens = cellNumber(tokens[index]);
    const estimateHours = cellNumber(hours[index]);
    if (estimateTokens === "invalid" || estimateHours === "invalid")
      return "invalid";
    const assignee = assignees[index];
    steps.push({
      Title: title,
      EstimateTokens: estimateTokens,
      EstimateHours: decimal(estimateHours),
      AssigneeId: typeof assignee === "string" && assignee ? assignee : null,
    });
  }

  return steps;
}

/** Тело создания и сохранения черновика: у версии одни и те же поля и шаги. */
function buildPlanBody(
  form: FormData,
): UpdateStagePlanRequest | { error: string } {
  const plannedTokens = numberField(form, "plannedTokens");
  const calendarDays = numberField(form, "plannedCalendarDays");
  const activeHours = numberField(form, "plannedActiveHours");
  const peopleHours = numberField(form, "plannedPeopleHours");
  if (
    plannedTokens === "invalid" ||
    calendarDays === "invalid" ||
    activeHours === "invalid" ||
    peopleHours === "invalid"
  )
    return { error: "Оценки должны быть числами." };
  if (calendarDays !== null && !Number.isInteger(calendarDays))
    return { error: "Календарных дней — целое число." };

  const steps = collectSteps(form);
  if (steps === "invalid") return { error: "Оценки шага должны быть числами." };

  return {
    DueDate: optionalText(form, "dueDate") ?? null,
    PlannedTokens: plannedTokens,
    PlannedTokensBasis: tokensBasis(form),
    PlannedActiveHours: decimal(activeHours),
    PlannedPeopleHours: decimal(peopleHours),
    PlannedCalendarDays: calendarDays,
    Note: optionalText(form, "note") ?? null,
    Steps: steps,
  };
}

function cellNumber(value: FormDataEntryValue | undefined): NumberField {
  const raw = typeof value === "string" ? value.trim() : "";
  if (!raw) return null;
  const parsed = Number(raw.replace(",", "."));
  return Number.isFinite(parsed) ? parsed : "invalid";
}

function percentOf(completed: number, total: number): number | null {
  return total === 0 ? null : (completed / total) * 100;
}

/** План стадии: версии, шаги, baseline, утверждение и копирование. */
export default function Plan() {
  const { user, stage, plans, projectStages, developers } =
    useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const [searchParams] = useSearchParams();
  const busy = navigation.state === "submitting";
  const canManage = canManagePlans(user.Role);
  const errors = result?.errors ?? {};

  const active = plans.find((plan) => plan.Status === "Active") ?? null;
  const latest = plans.at(0) ?? null;
  const requestedId = searchParams.get("plan");
  const selected =
    plans.find((plan) => plan.Id === requestedId) ?? active ?? latest;
  const stageProgress = percentOf(
    selected?.CompletedSteps ?? 0,
    selected?.TotalSteps ?? 0,
  );

  return (
    <Stack>
      <div>
        <Group justify="space-between" align="start">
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
              <Text size="sm" c="dimmed">
                стадия {stage.Key}
              </Text>
              <Link to={`/stages/${stage.Id}`}>Карточка стадии</Link>
            </Group>
          </div>
          <Link to="/plans">← Ко всем планам</Link>
        </Group>
      </div>

      {stage.ArchivedAt ? (
        <Alert color="gray" title="Стадия в архиве">
          План доступен только для чтения: стадия в архиве с{" "}
          {formatDateTime(stage.ArchivedAt)}.
        </Alert>
      ) : null}

      {result?.error ? (
        <Alert color="red" role="alert">
          <Stack gap={4}>
            <Text>{result.error}</Text>
            {Object.keys(errors).length > 0 ? (
              <ul style={{ margin: 0, paddingLeft: 18 }}>
                {Object.entries(errors).map(([field, message]) => (
                  <li key={field}>{message}</li>
                ))}
              </ul>
            ) : null}
          </Stack>
        </Alert>
      ) : null}
      {result?.ok ? (
        <Alert color="green" role="status">
          {result.ok}
        </Alert>
      ) : null}

      <SimpleGrid cols={{ base: 2, sm: 3, lg: 6 }}>
        <Fact
          label="Версия"
          value={selected ? `v${String(selected.Version)}` : "—"}
        />
        <Fact
          label="Статус"
          value={
            selected ? (
              <Badge
                color={PLAN_STATUS_COLORS[selected.Status]}
                variant="light"
              >
                {PLAN_STATUS_LABELS[selected.Status]}
              </Badge>
            ) : (
              "нет плана"
            )
          }
        />
        <Fact
          label="Базовый"
          value={selected ? (selected.IsBaseline ? "да" : "нет") : "—"}
        />
        <Fact
          label="Срок"
          value={selected?.DueDate ? formatDate(selected.DueDate) : "—"}
        />
        <Fact
          label="Шаги"
          value={
            selected
              ? `${String(selected.CompletedSteps)} / ${String(selected.TotalSteps)}`
              : "—"
          }
        />
        <Fact
          label="Прогресс"
          value={
            stageProgress === null ? (
              "нет данных"
            ) : (
              <Stack gap={2}>
                <Progress value={stageProgress} size="sm" />
                <Text size="xs" c="dimmed">
                  {stageProgress.toFixed(0)} %
                </Text>
              </Stack>
            )
          }
        />
      </SimpleGrid>

      {selected ? (
        <Card withBorder padding="lg">
          <Stack>
            <Group justify="space-between">
              <Title order={3}>Оценки версии v{selected.Version}</Title>
              {selected.IsBaseline ? (
                <Badge color="teal" variant="outline">
                  базовый план
                </Badge>
              ) : null}
            </Group>
            <SimpleGrid cols={{ base: 2, sm: 3, lg: 5 }}>
              <Fact
                label="Токены"
                value={
                  selected.PlannedTokens === null ||
                  selected.PlannedTokens === undefined
                    ? "—"
                    : `${formatNumber(selected.PlannedTokens)} (${TOKENS_BASIS_LABELS[selected.PlannedTokensBasis]})`
                }
              />
              <Fact
                label="Активные часы ИИ"
                value={selected.PlannedActiveHours ?? "—"}
              />
              <Fact
                label="Человеко-часы"
                value={selected.PlannedPeopleHours ?? "—"}
              />
              <Fact
                label="Календарные дни"
                value={selected.PlannedCalendarDays ?? "—"}
              />
              <Fact label="Автор" value={selected.CreatedByName ?? "—"} />
            </SimpleGrid>
            {selected.Note ? (
              <Text size="sm">
                <Text span fw={600}>
                  Комментарий:{" "}
                </Text>
                {selected.Note}
              </Text>
            ) : null}
            {selected.ChangeReason ? (
              <Text size="sm">
                <Text span fw={600}>
                  Причина изменения:{" "}
                </Text>
                {selected.ChangeReason}
              </Text>
            ) : null}
            {selected.ApprovedAt ? (
              <Text size="sm" c="dimmed">
                Утвердил {selected.ApprovedByName ?? "—"}{" "}
                {formatDateTime(selected.ApprovedAt)}.
              </Text>
            ) : null}
            {selected.ArchivedAt ? (
              <Text size="sm" c="dimmed">
                В архиве с {formatDateTime(selected.ArchivedAt)}
                {selected.ArchiveReason ? `: ${selected.ArchiveReason}` : "."}
              </Text>
            ) : null}
          </Stack>
        </Card>
      ) : (
        <Alert color="blue" title="План не задан">
          У стадии ещё нет ни одной версии плана: создайте черновик, заполните
          шаги и утвердите его.
        </Alert>
      )}

      {selected ? (
        <Card withBorder padding="lg" id="steps">
          <Stack>
            <Group justify="space-between">
              <Title order={3}>Шаги версии v{selected.Version}</Title>
              {selected.Status === "Active" && stage.CanUpdateSteps ? (
                <Text size="sm" c="dimmed">
                  Статус шага меняет участник стадии или тимлид
                </Text>
              ) : null}
            </Group>
            {selected.Steps.length === 0 ? (
              <Text c="dimmed">В версии нет шагов.</Text>
            ) : (
              <Table.ScrollContainer minWidth={760}>
                <Table verticalSpacing="xs">
                  <Table.Thead>
                    <Table.Tr>
                      <Table.Th>№</Table.Th>
                      <Table.Th>Шаг</Table.Th>
                      <Table.Th>Токены</Table.Th>
                      <Table.Th>Часы</Table.Th>
                      <Table.Th>Ответственный</Table.Th>
                      <Table.Th>Статус</Table.Th>
                      <Table.Th>Завершён</Table.Th>
                    </Table.Tr>
                  </Table.Thead>
                  <Table.Tbody>
                    {selected.Steps.map((step) => (
                      <Table.Tr key={step.Id}>
                        <Table.Td>{step.Seq}</Table.Td>
                        <Table.Td>{step.Title}</Table.Td>
                        <Table.Td>
                          {step.EstimateTokens === null ||
                          step.EstimateTokens === undefined
                            ? "—"
                            : formatNumber(step.EstimateTokens)}
                        </Table.Td>
                        <Table.Td>{step.EstimateHours ?? "—"}</Table.Td>
                        <Table.Td>{step.AssigneeName ?? "—"}</Table.Td>
                        <Table.Td>
                          {selected.Status === "Active" &&
                          stage.CanUpdateSteps ? (
                            <Form method="post">
                              <input type="hidden" name="intent" value="step" />
                              <input
                                type="hidden"
                                name="stepId"
                                value={step.Id}
                              />
                              <Group gap={4} wrap="nowrap">
                                <NativeSelect
                                  name="status"
                                  size="xs"
                                  defaultValue={step.Status}
                                  data={STEP_STATUS_OPTIONS}
                                />
                                <Button
                                  type="submit"
                                  size="compact-xs"
                                  variant="light"
                                  loading={busy}
                                >
                                  ОК
                                </Button>
                              </Group>
                            </Form>
                          ) : (
                            <Badge
                              color={STEP_STATUS_COLORS[step.Status]}
                              variant="light"
                            >
                              {STEP_STATUS_LABELS[step.Status]}
                            </Badge>
                          )}
                        </Table.Td>
                        <Table.Td>
                          {step.CompletedAt ? (
                            <Stack gap={0}>
                              <Text size="sm">
                                {formatDateTime(step.CompletedAt)}
                              </Text>
                              <Text size="xs" c="dimmed">
                                {step.CompletedByName ?? "—"}
                              </Text>
                            </Stack>
                          ) : (
                            "—"
                          )}
                        </Table.Td>
                      </Table.Tr>
                    ))}
                  </Table.Tbody>
                </Table>
              </Table.ScrollContainer>
            )}
          </Stack>
        </Card>
      ) : null}

      {selected?.Status === "Draft" && canManage && !stage.ArchivedAt ? (
        <Card withBorder padding="lg">
          <Form method="post" key={`edit-${selected.Id}`}>
            <input type="hidden" name="intent" value="update" />
            <input type="hidden" name="planId" value={selected.Id} />
            <Stack>
              <Title order={3}>
                Редактировать черновик v{selected.Version}
              </Title>
              <Text size="sm" c="dimmed">
                Сохранение заменяет оценки и шаги черновика. Номер версии и
                история изменения не меняются.
              </Text>
              <SimpleGrid cols={{ base: 1, sm: 2 }}>
                <TextInput
                  name="dueDate"
                  label="Срок"
                  type="date"
                  defaultValue={selected.DueDate ?? undefined}
                  error={errors.DueDate}
                />
                <TextInput
                  name="plannedCalendarDays"
                  label="Календарные дни"
                  type="number"
                  min={1}
                  defaultValue={selected.PlannedCalendarDays ?? undefined}
                  error={errors.PlannedCalendarDays}
                />
              </SimpleGrid>
              <SimpleGrid cols={{ base: 1, sm: 2 }}>
                <TextInput
                  name="plannedTokens"
                  label="Токены"
                  type="number"
                  min={0}
                  defaultValue={selected.PlannedTokens ?? undefined}
                  error={errors.PlannedTokens}
                />
                <NativeSelect
                  name="plannedTokensBasis"
                  label="База токенов"
                  defaultValue={selected.PlannedTokensBasis}
                  data={[
                    { value: "Total", label: TOKENS_BASIS_LABELS.Total },
                    { value: "Io", label: TOKENS_BASIS_LABELS.Io },
                  ]}
                />
              </SimpleGrid>
              <SimpleGrid cols={{ base: 1, sm: 2 }}>
                <TextInput
                  name="plannedActiveHours"
                  label="Активные часы ИИ"
                  type="number"
                  min={0}
                  step="0.01"
                  defaultValue={selected.PlannedActiveHours ?? undefined}
                  error={errors.PlannedActiveHours}
                />
                <TextInput
                  name="plannedPeopleHours"
                  label="Человеко-часы"
                  type="number"
                  min={0}
                  step="0.01"
                  defaultValue={selected.PlannedPeopleHours ?? undefined}
                  error={errors.PlannedPeopleHours}
                />
              </SimpleGrid>
              <Textarea
                name="note"
                label="Комментарий"
                minRows={2}
                defaultValue={selected.Note ?? undefined}
                error={errors.Note}
              />
              <StepsEditor
                developers={developers}
                initial={selected.Steps.map((step) => ({
                  Title: step.Title,
                  EstimateTokens: step.EstimateTokens,
                  EstimateHours: step.EstimateHours,
                  AssigneeId: step.AssigneeId,
                }))}
              />
              <Group>
                <Button type="submit" variant="light" loading={busy}>
                  Сохранить черновик
                </Button>
              </Group>
            </Stack>
          </Form>
        </Card>
      ) : null}

      {selected?.Status === "Draft" && canManage && !stage.ArchivedAt ? (
        <Card withBorder padding="lg">
          <Form method="post">
            <input type="hidden" name="intent" value="activate" />
            <input type="hidden" name="planId" value={selected.Id} />
            <Stack>
              <Title order={3}>Утвердить черновик v{selected.Version}</Title>
              <Text size="sm" c="dimmed">
                {active
                  ? `Активный план v${String(active.Version)} уйдёт в архив. Причина изменения обязательна и попадёт в историю.`
                  : "После утверждения версия станет активной. Первая утверждённая версия считается базовым планом."}
              </Text>
              <TextInput
                name="reason"
                label={active ? "Причина изменения" : "Комментарий"}
                description={
                  active
                    ? "Обязательна при замене активного плана"
                    : "Необязательно"
                }
                required={Boolean(active)}
                error={errors.Reason}
              />
              <Group>
                <Button type="submit" loading={busy}>
                  Утвердить план
                </Button>
              </Group>
            </Stack>
          </Form>
        </Card>
      ) : null}

      {canManage && !stage.ArchivedAt ? (
        <SimpleGrid cols={{ base: 1, lg: 2 }}>
          <Card withBorder padding="lg">
            <Form method="post" key={`create-${String(plans.length)}`}>
              <input type="hidden" name="intent" value="create" />
              <Stack>
                <Title order={3}>Новый черновик</Title>
                <Text size="sm" c="dimmed">
                  Черновик не влияет на прогресс, пока его не утвердят.
                </Text>
                <SimpleGrid cols={{ base: 1, sm: 2 }}>
                  <TextInput
                    name="dueDate"
                    label="Срок"
                    type="date"
                    error={errors.DueDate}
                  />
                  <TextInput
                    name="plannedCalendarDays"
                    label="Календарные дни"
                    type="number"
                    min={1}
                    error={errors.PlannedCalendarDays}
                  />
                </SimpleGrid>
                <SimpleGrid cols={{ base: 1, sm: 2 }}>
                  <TextInput
                    name="plannedTokens"
                    label="Токены"
                    type="number"
                    min={0}
                    error={errors.PlannedTokens}
                  />
                  <NativeSelect
                    name="plannedTokensBasis"
                    label="База токенов"
                    defaultValue="Total"
                    data={[
                      { value: "Total", label: TOKENS_BASIS_LABELS.Total },
                      { value: "Io", label: TOKENS_BASIS_LABELS.Io },
                    ]}
                  />
                </SimpleGrid>
                <SimpleGrid cols={{ base: 1, sm: 2 }}>
                  <TextInput
                    name="plannedActiveHours"
                    label="Активные часы ИИ"
                    type="number"
                    min={0}
                    step="0.01"
                    error={errors.PlannedActiveHours}
                  />
                  <TextInput
                    name="plannedPeopleHours"
                    label="Человеко-часы"
                    type="number"
                    min={0}
                    step="0.01"
                    error={errors.PlannedPeopleHours}
                  />
                </SimpleGrid>
                <Textarea
                  name="note"
                  label="Комментарий"
                  minRows={2}
                  error={errors.Note}
                />
                <StepsEditor developers={developers} />
                <Group>
                  <Button type="submit" loading={busy}>
                    Создать черновик
                  </Button>
                </Group>
              </Stack>
            </Form>
          </Card>

          <Card withBorder padding="lg">
            <Form method="post">
              <input type="hidden" name="intent" value="copy" />
              <Stack>
                <Title order={3}>Копировать план</Title>
                <Text size="sm" c="dimmed">
                  Шаги и оценки копируются в новый черновик. Источник — любая
                  версия этой стадии или последний план другой стадии проекта.
                </Text>
                <NativeSelect
                  name="sourcePlanId"
                  label="План-источник"
                  data={sourceOptions(plans, projectStages, stage.Id)}
                />
                <Group>
                  <Button type="submit" variant="default" loading={busy}>
                    Создать копию
                  </Button>
                </Group>
              </Stack>
            </Form>
          </Card>
        </SimpleGrid>
      ) : !canManage ? (
        <Alert color="blue" variant="light">
          Создавать и утверждать версии плана может тимлид, руководитель или
          администратор. Статусы шагов активного плана меняет участник стадии.
        </Alert>
      ) : null}

      <Card withBorder padding="lg">
        <Stack>
          <Title order={3}>История версий</Title>
          {plans.length === 0 ? (
            <Text c="dimmed">Версий пока нет.</Text>
          ) : (
            <Table.ScrollContainer minWidth={900}>
              <Table verticalSpacing="xs">
                <Table.Thead>
                  <Table.Tr>
                    <Table.Th>Версия</Table.Th>
                    <Table.Th>Статус</Table.Th>
                    <Table.Th>Базовый</Table.Th>
                    <Table.Th>Создан</Table.Th>
                    <Table.Th>Утверждён</Table.Th>
                    <Table.Th>Шаги</Table.Th>
                    <Table.Th>Причина</Table.Th>
                    <Table.Th />
                  </Table.Tr>
                </Table.Thead>
                <Table.Tbody>
                  {plans.map((plan) => {
                    const percent = progressValue(plan.ProgressPercent);
                    return (
                      <Table.Tr key={plan.Id}>
                        <Table.Td>v{plan.Version}</Table.Td>
                        <Table.Td>
                          <Badge
                            color={PLAN_STATUS_COLORS[plan.Status]}
                            variant="light"
                          >
                            {PLAN_STATUS_LABELS[plan.Status]}
                          </Badge>
                        </Table.Td>
                        <Table.Td>{plan.IsBaseline ? "да" : "—"}</Table.Td>
                        <Table.Td>
                          {formatDateTime(plan.CreatedAt)}
                          {plan.CreatedByName ? ` · ${plan.CreatedByName}` : ""}
                        </Table.Td>
                        <Table.Td>
                          {plan.ApprovedAt
                            ? `${formatDateTime(plan.ApprovedAt)}${plan.ApprovedByName ? ` · ${plan.ApprovedByName}` : ""}`
                            : "—"}
                        </Table.Td>
                        <Table.Td>
                          {`${String(plan.CompletedSteps)} / ${String(plan.TotalSteps)}`}
                          {percent === null ? "" : ` · ${percent.toFixed(0)} %`}
                        </Table.Td>
                        <Table.Td>
                          {plan.ArchiveReason ?? plan.ChangeReason ?? "—"}
                        </Table.Td>
                        <Table.Td>
                          <Link to={`/plans/${stage.Id}?plan=${plan.Id}#steps`}>
                            {selected?.Id === plan.Id ? "Выбрана" : "Показать"}
                          </Link>
                        </Table.Td>
                      </Table.Tr>
                    );
                  })}
                </Table.Tbody>
              </Table>
            </Table.ScrollContainer>
          )}
        </Stack>
      </Card>

      <Text size="sm" c="dimmed">
        Базовый план — первая утверждённая версия; он не редактируется. Любое
        изменение оформляется новой версией с причиной.
      </Text>
    </Stack>
  );
}

type StepRow = {
  key: number;
  title: string;
  tokens: string;
  hours: string;
  assigneeId: string;
};

let nextStepKey = 1;

function emptyStep(): StepRow {
  nextStepKey += 1;
  return { key: nextStepKey, title: "", tokens: "", hours: "", assigneeId: "" };
}

function stepRow(step: StageStepInput): StepRow {
  nextStepKey += 1;
  return {
    key: nextStepKey,
    title: step.Title,
    tokens:
      step.EstimateTokens === null || step.EstimateTokens === undefined
        ? ""
        : String(step.EstimateTokens),
    hours: step.EstimateHours ?? "",
    assigneeId: step.AssigneeId ?? "",
  };
}

function StepsEditor({
  developers,
  initial,
}: {
  developers: DeveloperListItem[];
  initial?: StageStepInput[];
}) {
  const [rows, setRows] = useState<StepRow[]>(() =>
    initial && initial.length > 0
      ? initial.map((step) => stepRow(step))
      : [emptyStep()],
  );

  return (
    <Stack gap="xs">
      <Text size="sm" fw={500}>
        Шаги
      </Text>
      {rows.map((row, index) => (
        <Group key={row.key} align="flex-end" wrap="nowrap">
          <TextInput
            name="stepTitle"
            label={index === 0 ? "Название" : undefined}
            value={row.title}
            onChange={(event) => {
              const title = event.currentTarget.value;
              setRows((current) =>
                current.map((item) =>
                  item.key === row.key ? { ...item, title } : item,
                ),
              );
            }}
            style={{ flex: 2 }}
            size="xs"
          />
          <TextInput
            name="stepTokens"
            label={index === 0 ? "Токены" : undefined}
            type="number"
            min={0}
            value={row.tokens}
            onChange={(event) => {
              const tokens = event.currentTarget.value;
              setRows((current) =>
                current.map((item) =>
                  item.key === row.key ? { ...item, tokens } : item,
                ),
              );
            }}
            style={{ flex: 1 }}
            size="xs"
          />
          <TextInput
            name="stepHours"
            label={index === 0 ? "Часы" : undefined}
            type="number"
            min={0}
            step="0.01"
            value={row.hours}
            onChange={(event) => {
              const hours = event.currentTarget.value;
              setRows((current) =>
                current.map((item) =>
                  item.key === row.key ? { ...item, hours } : item,
                ),
              );
            }}
            style={{ flex: 1 }}
            size="xs"
          />
          <NativeSelect
            name="stepAssignee"
            label={index === 0 ? "Ответственный" : undefined}
            value={row.assigneeId}
            onChange={(event) => {
              const assigneeId = event.currentTarget.value;
              setRows((current) =>
                current.map((item) =>
                  item.key === row.key ? { ...item, assigneeId } : item,
                ),
              );
            }}
            data={[
              { value: "", label: "— не указан —" },
              ...developers.map((person) => ({
                value: person.Id,
                label: person.DisplayName || person.UserName,
              })),
            ]}
            style={{ flex: 2 }}
            size="xs"
          />
          <Button
            type="button"
            variant="subtle"
            color="red"
            size="xs"
            onClick={() => {
              setRows((current) =>
                current.length === 1
                  ? [emptyStep()]
                  : current.filter((item) => item.key !== row.key),
              );
            }}
          >
            Удалить
          </Button>
        </Group>
      ))}
      <Group>
        <Button
          type="button"
          variant="light"
          size="xs"
          onClick={() => {
            setRows((current) => [...current, emptyStep()]);
          }}
        >
          Добавить шаг
        </Button>
      </Group>
    </Stack>
  );
}

function sourceOptions(
  plans: StagePlanDetail[],
  projectStages: StageListItem[],
  currentStageId: string,
) {
  const own = plans.map((plan) => ({
    value: plan.Id,
    label: `v${String(plan.Version)} · ${PLAN_STATUS_LABELS[plan.Status]}`,
  }));
  const others = projectStages.flatMap((item) => {
    const latest = item.LatestPlan;
    if (item.Id === currentStageId || !latest) return [];
    return [
      {
        value: latest.Id,
        label: `${item.Title}: v${String(latest.Version)} · ${PLAN_STATUS_LABELS[latest.Status]}`,
      },
    ];
  });
  const options = [...own, ...others];
  return options.length > 0
    ? options
    : [{ value: "", label: "Нет планов для копирования" }];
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
