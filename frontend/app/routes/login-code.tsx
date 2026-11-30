import {
  Alert,
  Anchor,
  Button,
  Card,
  Center,
  Stack,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { useState } from "react";
import {
  data,
  Form,
  Link,
  redirect,
  useActionData,
  useNavigation,
} from "react-router";

import { apiContext, problemMessage } from "~/api/api.server";
import {
  postAuthLoginRecoveryCode,
  postAuthLoginTwoFactor,
} from "~/api/generated";
import { formText } from "~/lib/form";

import type { Route } from "./+types/login-code";

export function meta() {
  return [{ title: "Код входа — DevPlan" }];
}

export async function action({ request, context }: Route.ActionArgs) {
  const form = await request.formData();
  const code = formText(form, "code").trim();
  const recovery = formText(form, "kind") === "recovery";
  if (!code) return data({ error: "Введите код." }, { status: 400 });

  const client = context.get(apiContext);
  const options = { client, body: { Code: code } };
  const {
    data: result,
    error,
    response,
  } = recovery
    ? await postAuthLoginRecoveryCode(options)
    : await postAuthLoginTwoFactor(options);
  if (result?.Next === "Done") return redirect("/");

  return data(
    { error: problemMessage(error, "Не удалось войти. Повторите позже.") },
    { status: response?.status ?? 502 },
  );
}

/** Шаг 2 входа: код из приложения-аутентификатора или код восстановления. */
export default function LoginCode() {
  const result = useActionData<typeof action>();
  const navigation = useNavigation();
  const [recovery, setRecovery] = useState(false);

  return (
    <Center mih="100vh" p="md">
      <Card withBorder shadow="sm" padding="lg" w={380}>
        <Form method="post">
          <Stack>
            <Title order={2}>Второй фактор</Title>
            <Text size="sm">
              {recovery
                ? "Введите один из кодов восстановления, сохранённых при подключении. Каждый код действует один раз."
                : "Введите 6-значный код из приложения-аутентификатора на телефоне."}
            </Text>
            {result?.error ? (
              <Alert color="red" role="alert">
                {result.error}
              </Alert>
            ) : null}
            <input
              type="hidden"
              name="kind"
              value={recovery ? "recovery" : "app"}
            />
            <TextInput
              key={recovery ? "recovery" : "app"}
              name="code"
              label={recovery ? "Код восстановления" : "Код из приложения"}
              autoComplete="one-time-code"
              inputMode={recovery ? "text" : "numeric"}
              required
              autoFocus
            />
            <Button type="submit" loading={navigation.state === "submitting"}>
              Войти
            </Button>
            <Anchor
              component="button"
              type="button"
              size="sm"
              onClick={() => {
                setRecovery(!recovery);
              }}
            >
              {recovery
                ? "Ввести код из приложения"
                : "Нет телефона? Войти по коду восстановления"}
            </Anchor>
            <Anchor component={Link} to="/login" size="sm">
              Войти заново
            </Anchor>
          </Stack>
        </Form>
      </Card>
    </Center>
  );
}
