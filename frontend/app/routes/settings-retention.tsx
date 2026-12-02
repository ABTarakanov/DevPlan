import {
  Alert,
  Button,
  Card,
  Group,
  SimpleGrid,
  Stack,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import {
  data,
  Form,
  useActionData,
  useLoaderData,
  useNavigation,
} from "react-router";

import { apiContext, problemMessage } from "~/api/api.server";
import {
  getSettingsRetention,
  postSettingsRetentionRun,
  putSettingsRetention,
  type RetentionCleanupResult,
  type UpdateRetentionSettingsRequest,
} from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formText } from "~/lib/form";

import type { Route } from "./+types/settings-retention";

export function meta() {
  return [{ title: "Хранение данных — DevPlan" }];
}

export async function loader({ context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  if (user.Role !== "Admin")
    throw new Response("Настройки хранения доступны только администратору.", {
      status: 403,
    });
  const { data: settings, response } = await getSettingsRetention({
    client: context.get(apiContext),
  });
  if (!settings)
    throw new Response("Не удалось загрузить настройки хранения.", {
      status: response?.status ?? 502,
    });
  return { settings };
}

type ActionResult = {
  ok?: string;
  error?: string;
  cleanup?: RetentionCleanupResult;
};

const FIELDS: Array<{
  name: keyof UpdateRetentionSettingsRequest;
  label: string;
  description: string;
}> = [
  {
    name: "TurnsDays",
    label: "Сырые ходы, дней",
    description: "После срока ходы агрегируются в дневные метрики и удаляются.",
  },
  {
    name: "SessionsMonths",
    label: "Сессии, месяцев",
    description: "Агрегаты остаются, сырые сессии удаляются.",
  },
  {
    name: "CommitsMonths",
    label: "Коммиты, месяцев",
    description: "История коммитов без diff и файлов.",
  },
  {
    name: "DailyMetricsMonths",
    label: "Дневные метрики, месяцев",
    description: "Агрегированные показатели по дням.",
  },
  {
    name: "ForecastMonths",
    label: "Снимки прогноза, месяцев",
    description: "История ETA и health.",
  },
  {
    name: "AuditMonths",
    label: "Аудит, месяцев",
    description: "Кто и что менял, включая доступ к персональным данным.",
  },
  {
    name: "IngestDays",
    label: "Батчи приёма, дней",
    description: "Служебные батчи и события ingestion.",
  },
  {
    name: "AlertsMonths",
    label: "Закрытые алерты, месяцев",
    description: "Открытые и подтверждённые алерты не удаляются.",
  },
];

function numberField(form: FormData, name: string): number | null {
  const value = Number(formText(form, name));
  return Number.isInteger(value) && value > 0 ? value : null;
}

export async function action({ request, context }: Route.ActionArgs) {
  const user = await requireUser(context);
  if (user.Role !== "Admin")
    return data<ActionResult>(
      { error: "Настройки хранения доступны только администратору." },
      { status: 403 },
    );

  const form = await request.formData();
  const intent = formText(form, "intent");
  const client = context.get(apiContext);

  if (intent === "run") {
    const {
      data: run,
      error,
      response,
    } = await postSettingsRetentionRun({ client });
    if (!run)
      return data<ActionResult>(
        { error: problemMessage(error, "Не удалось запустить очистку.") },
        { status: response?.status ?? 502 },
      );
    return data<ActionResult>({
      ok: `Очистка выполнена ${run.RanAt}.`,
      cleanup: run.Result,
    });
  }

  const body: Partial<UpdateRetentionSettingsRequest> = {};
  for (const field of FIELDS) {
    const value = numberField(form, field.name);
    if (value === null)
      return data<ActionResult>(
        {
          error: `Поле «${field.label}» должно быть целым положительным числом.`,
        },
        { status: 400 },
      );
    body[field.name] = value;
  }

  const {
    data: saved,
    error,
    response,
  } = await putSettingsRetention({
    client,
    body: body as UpdateRetentionSettingsRequest,
  });
  if (!saved)
    return data<ActionResult>(
      {
        error: problemMessage(
          error,
          "Не удалось сохранить настройки хранения.",
        ),
      },
      { status: response?.status ?? 502 },
    );
  return data<ActionResult>({ ok: "Настройки хранения сохранены." });
}

function CleanupSummary({ cleanup }: { cleanup: RetentionCleanupResult }) {
  const rows: Array<[string, number]> = [
    ["Дневных агрегатов", cleanup.AggregatedDailyMetrics],
    ["Сырых ходов", cleanup.DeletedTurns],
    ["Сессий", cleanup.DeletedSessions],
    ["Коммитов", cleanup.DeletedCommits],
    ["Снимков прогноза", cleanup.DeletedForecastSnapshots],
    ["Записей аудита", cleanup.DeletedAuditEntries],
    ["Батчей приёма", cleanup.DeletedIngestBatches],
    ["Событий приёма", cleanup.DeletedIngestEvents],
    ["Алертов", cleanup.DeletedAlerts],
  ];
  return (
    <SimpleGrid cols={{ base: 1, sm: 3, lg: 5 }}>
      {rows.map(([label, value]) => (
        <Card withBorder padding="sm" key={label}>
          <Text size="xs" c="dimmed">
            {label}
          </Text>
          <Text fw={700}>{value}</Text>
        </Card>
      ))}
    </SimpleGrid>
  );
}

/** Настройки retention: сроки хранения и ручной запуск очистки. */
export default function SettingsRetention() {
  const { settings } = useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const busy = navigation.state === "submitting";

  return (
    <Stack>
      <div>
        <Title order={1}>Хранение данных</Title>
        <Text c="dimmed" mt={4}>
          Сроки хранения сырых данных и агрегатов. Уменьшение срока применяется
          к новым данным; старая история удаляется фоновой задачей раз в сутки.
        </Text>
      </div>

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
      {result?.cleanup ? <CleanupSummary cleanup={result.cleanup} /> : null}

      <Card withBorder padding="lg">
        <Form method="post">
          <input type="hidden" name="intent" value="save" />
          <SimpleGrid cols={{ base: 1, sm: 2, lg: 4 }}>
            {FIELDS.map((field) => (
              <TextInput
                key={field.name}
                label={field.label}
                description={field.description}
                name={field.name}
                type="number"
                min={1}
                defaultValue={settings[field.name]}
                required
              />
            ))}
          </SimpleGrid>
          <Group mt="md">
            <Button type="submit" loading={busy}>
              Сохранить
            </Button>
          </Group>
        </Form>
      </Card>

      <Card withBorder padding="lg">
        <Group justify="space-between" align="start">
          <div>
            <Title order={3}>Очистка сейчас</Title>
            <Text size="sm" c="dimmed" mt={4}>
              Агрегирует старые ходы в дневные метрики, затем удаляет данные по
              срокам выше. Действие записывается в аудит.
            </Text>
          </div>
          <Form method="post">
            <input type="hidden" name="intent" value="run" />
            <Button type="submit" color="orange" loading={busy}>
              Запустить очистку
            </Button>
          </Form>
        </Group>
      </Card>
    </Stack>
  );
}
