import {
  Alert,
  Button,
  Card,
  Center,
  Code,
  Image,
  List,
  Stack,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import QRCode from "qrcode";
import {
  data,
  Form,
  Link,
  Navigate,
  redirect,
  type ShouldRevalidateFunctionArgs,
  useActionData,
  useLoaderData,
  useNavigation,
} from "react-router";

import { apiContext, problemMessage } from "~/api/api.server";
import {
  postAuthTwoFactorEnable,
  postAuthTwoFactorSetup,
} from "~/api/generated";
import { RecoveryCodes } from "~/auth/RecoveryCodes";
import { currentUser } from "~/auth/session.server";
import { formText } from "~/lib/form";

import type { Route } from "./+types/setup-2fa";

export function meta() {
  return [{ title: "Подключение второго фактора — DevPlan" }];
}

export async function loader({ context }: Route.LoaderArgs) {
  const user = await currentUser(context);
  if (!user) throw redirect("/login");
  // Уже подключён — не переадресация: без JS loader выполняется сразу после action в том же запросе, и переход
  // на главную скрыл бы только что выданные коды. Страница уходит на главную сама, если кодов в ответе нет.
  // Признак «подключён» — TwoFactorEnabled: при выключенном в настройках факторе полный доступ есть и без него, а экран
  // нужен (подключить заранее, из профиля). Подключён, но сессия по паролю (фактор включили обратно) — вход заново с кодом.
  if (user.TwoFactorEnabled) {
    if (user.FullAccess) return { connected: true as const };
    throw redirect("/login");
  }

  const { data: setup } = await postAuthTwoFactorSetup({
    client: context.get(apiContext),
  });
  if (!setup) throw redirect("/login");

  const qr = await QRCode.toDataURL(setup.AuthenticatorUri, {
    margin: 1,
    width: 220,
  });
  return {
    connected: false as const,
    sharedKey: setup.SharedKey,
    qr,
    // Второй фактор выключен администратором — подключение по желанию, можно вернуться к работе.
    optional: !user.TwoFactorRequired,
  };
}

export async function action({ request, context }: Route.ActionArgs) {
  const form = await request.formData();
  const code = formText(form, "code").trim();
  if (!code)
    return data({ error: "Введите код из приложения." }, { status: 400 });

  const {
    data: result,
    error,
    response,
  } = await postAuthTwoFactorEnable({
    client: context.get(apiContext),
    body: { Code: code },
  });
  if (!result) {
    return data(
      {
        error: problemMessage(error, "Не удалось подключить. Повторите позже."),
      },
      { status: response?.status ?? 502 },
    );
  }
  return { recoveryCodes: result.RecoveryCodes };
}

/** После подключения коды показываются один раз: не перезапрашивать страницу. */
export function shouldRevalidate({
  actionResult,
  defaultShouldRevalidate,
}: ShouldRevalidateFunctionArgs) {
  if (
    typeof actionResult === "object" &&
    actionResult !== null &&
    "recoveryCodes" in actionResult
  )
    return false;
  return defaultShouldRevalidate;
}

/** Подключение приложения-аутентификатора: обязательно для всех перед работой с данными. */
export default function SetupTwoFactor() {
  const setup = useLoaderData<typeof loader>();
  const result = useActionData<typeof action>();
  const navigation = useNavigation();

  if (result && "recoveryCodes" in result) {
    return (
      <Center mih="100vh" p="md">
        <Card withBorder shadow="sm" padding="lg" w={480}>
          <Stack>
            <Title order={2}>Второй фактор подключён</Title>
            <RecoveryCodes codes={result.recoveryCodes} />
            <Button component={Link} to="/">
              Я сохранил коды — продолжить
            </Button>
          </Stack>
        </Card>
      </Center>
    );
  }

  if (setup.connected) return <Navigate to="/" replace />;
  const { sharedKey, qr, optional } = setup;

  return (
    <Center mih="100vh" p="md">
      <Card withBorder shadow="sm" padding="lg" w={480}>
        <Stack>
          <Title order={2}>Подключите второй фактор</Title>
          <Text size="sm">
            {optional
              ? "Сейчас второй фактор выключен администратором и вход идёт по паролю. Подключите приложение заранее: когда фактор включат, при входе понадобится код."
              : "Для входа кроме пароля нужен код из приложения на телефоне. Без этого шага работать с данными нельзя."}
          </Text>
          <List type="ordered" size="sm" spacing="xs">
            <List.Item>
              Установите приложение-аутентификатор (Яндекс Ключ, Google
              Authenticator или аналог).
            </List.Item>
            <List.Item>Отсканируйте QR-код или введите ключ вручную.</List.Item>
            <List.Item>
              Введите 6-значный код, который покажет приложение.
            </List.Item>
          </List>
          <Stack align="center" gap="xs">
            <Image
              src={qr}
              alt="QR-код для приложения-аутентификатора"
              w={180}
              h={180}
            />
            <Text size="sm">Ключ для ручного ввода:</Text>
            <Code fz="sm">{sharedKey}</Code>
          </Stack>
          <Form method="post">
            <Stack>
              {result?.error ? (
                <Alert color="red" role="alert">
                  {result.error}
                </Alert>
              ) : null}
              <TextInput
                name="code"
                label="Код из приложения"
                autoComplete="one-time-code"
                inputMode="numeric"
                required
                autoFocus
              />
              <Button type="submit" loading={navigation.state === "submitting"}>
                Подключить
              </Button>
            </Stack>
          </Form>
          {optional ? (
            <Button component={Link} to="/profile" variant="subtle" size="xs">
              Не сейчас — вернуться к работе
            </Button>
          ) : (
            <Form method="post" action="/logout">
              <Button type="submit" variant="subtle" size="xs">
                Выйти
              </Button>
            </Form>
          )}
        </Stack>
      </Card>
    </Center>
  );
}
