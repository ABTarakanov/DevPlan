import {
  Alert,
  Button,
  Card,
  PasswordInput,
  Stack,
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
  getAuthTwoFactor,
  postAuthPassword,
  postAuthTwoFactorRecoveryCodes,
} from "~/api/generated";
import { RecoveryCodes } from "~/auth/RecoveryCodes";
import { requireUser } from "~/auth/session.server";
import { formText } from "~/lib/form";

import type { Route } from "./+types/profile";

export function meta() {
  return [{ title: "Мой профиль — DevPlan" }];
}

export async function loader({ context }: Route.LoaderArgs) {
  const user = await requireUser(context);
  const { data: status } = await getAuthTwoFactor({
    client: context.get(apiContext),
  });
  return { user, recoveryCodesLeft: status?.RecoveryCodesLeft ?? null };
}

type ActionResult = {
  form: "password" | "codes";
  ok?: string;
  error?: string;
  recoveryCodes?: string[];
};

export async function action({ request, context }: Route.ActionArgs) {
  const form = await request.formData();
  const client = context.get(apiContext);

  if (formText(form, "intent") === "codes") {
    const {
      data: result,
      error,
      response,
    } = await postAuthTwoFactorRecoveryCodes({
      client,
      body: { Code: formText(form, "code").trim() },
    });
    if (!result)
      return data<ActionResult>(
        {
          form: "codes",
          error: problemMessage(error, "Не удалось выдать коды."),
        },
        { status: response?.status ?? 502 },
      );
    return data<ActionResult>({
      form: "codes",
      recoveryCodes: result.RecoveryCodes,
    });
  }

  const newPassword = formText(form, "newPassword");
  if (newPassword !== formText(form, "repeatPassword"))
    return data<ActionResult>(
      { form: "password", error: "Новый пароль и повтор не совпадают." },
      { status: 400 },
    );

  const { error, response } = await postAuthPassword({
    client,
    body: {
      CurrentPassword: formText(form, "currentPassword"),
      NewPassword: newPassword,
    },
  });
  if (!response?.ok)
    return data<ActionResult>(
      {
        form: "password",
        error: problemMessage(error, "Не удалось сменить пароль."),
      },
      { status: response?.status ?? 502 },
    );
  return data<ActionResult>({
    form: "password",
    ok: "Пароль сменён. На других устройствах нужно войти заново.",
  });
}

/** «Мой профиль»: смена своего пароля и коды восстановления второго фактора. */
export default function Profile() {
  const { user, recoveryCodesLeft } = useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const busy = navigation.state === "submitting";
  const passwordResult = result?.form === "password" ? result : undefined;
  const codesResult = result?.form === "codes" ? result : undefined;

  return (
    <Stack maw={560}>
      <Title order={1}>Мой профиль</Title>
      <Text>
        {user.DisplayName} ({user.UserName})
      </Text>

      <Card withBorder padding="lg">
        <Form method="post" key={passwordResult?.ok}>
          <input type="hidden" name="intent" value="password" />
          <Stack>
            <Title order={3}>Сменить пароль</Title>
            {passwordResult?.error ? (
              <Alert color="red" role="alert">
                {passwordResult.error}
              </Alert>
            ) : null}
            {passwordResult?.ok ? (
              <Alert color="green" role="status">
                {passwordResult.ok}
              </Alert>
            ) : null}
            <PasswordInput
              name="currentPassword"
              label="Текущий пароль"
              autoComplete="current-password"
              required
            />
            <PasswordInput
              name="newPassword"
              label="Новый пароль"
              description="Не короче 12 символов"
              autoComplete="new-password"
              required
            />
            <PasswordInput
              name="repeatPassword"
              label="Новый пароль ещё раз"
              autoComplete="new-password"
              required
            />
            <Button type="submit" loading={busy} w="fit-content">
              Сменить пароль
            </Button>
          </Stack>
        </Form>
      </Card>

      {user.TwoFactorEnabled ? null : (
        <Card withBorder padding="lg">
          <Stack>
            <Title order={3}>Второй фактор</Title>
            <Text size="sm">
              Приложение-аутентификатор не подключено. Сейчас вход по паролю
              (второй фактор выключен администратором); когда его включат, при
              входе понадобится код.
            </Text>
            <Button
              component={Link}
              to="/setup-2fa"
              variant="default"
              w="fit-content"
            >
              Подключить второй фактор
            </Button>
          </Stack>
        </Card>
      )}

      <Card withBorder padding="lg" hidden={!user.TwoFactorEnabled}>
        <Stack>
          <Title order={3}>Коды восстановления</Title>
          {recoveryCodesLeft !== null ? (
            <Text>Неиспользованных кодов: {recoveryCodesLeft}</Text>
          ) : null}
          {codesResult?.recoveryCodes ? (
            <RecoveryCodes codes={codesResult.recoveryCodes} />
          ) : (
            <Form method="post">
              <input type="hidden" name="intent" value="codes" />
              <Stack>
                <Text size="sm">
                  Новые коды заменят старые. Для подтверждения введите текущий
                  код из приложения-аутентификатора.
                </Text>
                {codesResult?.error ? (
                  <Alert color="red" role="alert">
                    {codesResult.error}
                  </Alert>
                ) : null}
                <TextInput
                  name="code"
                  label="Код из приложения"
                  autoComplete="one-time-code"
                  inputMode="numeric"
                  required
                />
                <Button
                  type="submit"
                  variant="default"
                  loading={busy}
                  w="fit-content"
                >
                  Выдать новые коды
                </Button>
              </Stack>
            </Form>
          )}
        </Stack>
      </Card>
    </Stack>
  );
}
