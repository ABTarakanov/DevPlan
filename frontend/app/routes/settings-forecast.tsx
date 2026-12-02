import {
  Alert,
  Button,
  Card,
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
import { getSettingsForecast, putSettingsForecast } from "~/api/generated";
import { requireUser } from "~/auth/session.server";
import { formText } from "~/lib/form";

import type { Route } from "./+types/settings-forecast";

export function meta() {
  return [{ title: "Пороги прогноза — DevPlan" }];
}

export async function loader({ context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  if (user.Role !== "Admin")
    throw new Response("Пороги прогноза доступны администратору.", {
      status: 403,
    });

  const { data: settings, response } = await getSettingsForecast({
    client: context.get(apiContext),
  });
  if (!settings)
    throw new Response("Не удалось загрузить пороги прогноза.", {
      status: response?.status ?? 502,
    });
  return { user, settings };
}

type ActionResult = { ok?: string; error?: string };

export async function action({ request, context }: Route.ActionArgs) {
  const user = await requireUser(context);
  if (user.Role !== "Admin")
    return data<ActionResult>(
      { error: "Пороги прогноза доступны администратору." },
      { status: 403 },
    );

  const form = await request.formData();
  const warning = parseDecimal(formText(form, "planFactWarningPercent"));
  const critical = parseDecimal(formText(form, "planFactCriticalPercent"));
  const tokenSpikeMultiplier = parseDecimal(
    formText(form, "tokenSpikeMultiplier"),
  );
  const atRiskDays = parseInteger(formText(form, "atRiskDays"));
  const idleStageDays = parseInteger(formText(form, "idleStageDays"));
  const agentOfflineHours = parseInteger(formText(form, "agentOfflineHours"));
  const tokenSpikeMinTokens = parseInteger(
    formText(form, "tokenSpikeMinTokens"),
  );

  if (
    warning === null ||
    critical === null ||
    tokenSpikeMultiplier === null ||
    atRiskDays === null ||
    idleStageDays === null ||
    agentOfflineHours === null ||
    tokenSpikeMinTokens === null
  )
    return data<ActionResult>(
      { error: "Все пороги должны быть числами." },
      { status: 400 },
    );
  if (warning <= 0 || critical <= warning)
    return data<ActionResult>(
      { error: "Критичный порог должен быть больше порога предупреждения." },
      { status: 400 },
    );

  const {
    data: updated,
    error,
    response,
  } = await putSettingsForecast({
    client: context.get(apiContext),
    body: {
      PlanFactWarningPercent: String(warning),
      PlanFactCriticalPercent: String(critical),
      AtRiskDays: atRiskDays,
      IdleStageDays: idleStageDays,
      AgentOfflineHours: agentOfflineHours,
      TokenSpikeMultiplier: String(tokenSpikeMultiplier),
      TokenSpikeMinTokens: tokenSpikeMinTokens,
    },
  });
  if (!updated)
    return data<ActionResult>(
      {
        error: problemMessage(error, "Не удалось сохранить пороги прогноза."),
      },
      { status: response?.status ?? 502 },
    );

  return data<ActionResult>({ ok: "Пороги прогноза сохранены." });
}

function parseDecimal(value: string): number | null {
  const normalized = value.trim().replace(",", ".");
  if (!normalized) return null;
  const parsed = Number(normalized);
  return Number.isFinite(parsed) ? parsed : null;
}

function parseInteger(value: string): number | null {
  const parsed = parseDecimal(value);
  return parsed !== null && Number.isInteger(parsed) ? parsed : null;
}

export default function SettingsForecast() {
  const { settings } = useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const busy = navigation.state === "submitting";

  return (
    <Stack>
      <div>
        <Title order={1}>Пороги прогноза</Title>
        <Text c="dimmed" mt={4}>
          Пороги организации для план / факта, health стадии и алертов.
          Изменения действуют на новые расчёты; уже сохранённые снимки прогноза
          не пересчитываются.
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

      <Card withBorder padding="lg">
        <Form method="post">
          <Stack>
            <SimpleGrid cols={{ base: 1, sm: 2 }}>
              <TextInput
                name="planFactWarningPercent"
                label="Порог предупреждения, %"
                description="Процент исполнения плана, с которого отклонение становится жёлтым. По умолчанию 110."
                type="number"
                min={1}
                max={100000}
                step={0.1}
                defaultValue={Number(settings.PlanFactWarningPercent)}
                required
              />
              <TextInput
                name="planFactCriticalPercent"
                label="Критичный порог, %"
                description="Процент исполнения плана, с которого отклонение становится красным. По умолчанию 130."
                type="number"
                min={1}
                max={100000}
                step={0.1}
                defaultValue={Number(settings.PlanFactCriticalPercent)}
                required
              />
              <TextInput
                name="atRiskDays"
                label="Порог риска, дней"
                description="Сколько дней после срока стадия остаётся «в риске», а не «просрочена». По умолчанию 7."
                type="number"
                min={0}
                max={365}
                defaultValue={settings.AtRiskDays}
                required
              />
              <TextInput
                name="idleStageDays"
                label="Простой стадии, дней"
                description="Сколько дней без активности на стадии в работе считать простоем. По умолчанию 3."
                type="number"
                min={1}
                max={365}
                defaultValue={settings.IdleStageDays}
                required
              />
              <TextInput
                name="agentOfflineHours"
                label="Офлайн агента, часов"
                description="Через сколько часов без heartbeat создать алерт. По умолчанию 24."
                type="number"
                min={1}
                max={8760}
                defaultValue={settings.AgentOfflineHours}
                required
              />
              <TextInput
                name="tokenSpikeMultiplier"
                label="Всплеск токенов, множитель"
                description="Во сколько раз день должен превысить среднее за 7 дней. По умолчанию 2,5."
                type="number"
                min={1}
                max={1000}
                step={0.1}
                defaultValue={Number(settings.TokenSpikeMultiplier)}
                required
              />
              <TextInput
                name="tokenSpikeMinTokens"
                label="Минимум токенов для всплеска"
                description="Ниже этого значения день не считается всплеском. По умолчанию 1 000 000."
                type="number"
                min={1}
                step={1000}
                defaultValue={settings.TokenSpikeMinTokens}
                required
              />
            </SimpleGrid>
            <Text size="xs" c="dimmed">
              Порог риска влияет на health: ETA позже срока, но в пределах
              порога — «риск»; дальше — «просрочено». Пороги отклонения
              применяются к токенам, активным и человеко-часам.
            </Text>
            <Button type="submit" loading={busy} w="fit-content">
              Сохранить
            </Button>
          </Stack>
        </Form>
      </Card>
    </Stack>
  );
}
