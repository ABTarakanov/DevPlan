import {
  Alert,
  Button,
  Card,
  Center,
  PasswordInput,
  Stack,
  TextInput,
  Title,
} from "@mantine/core";
import {
  data,
  Form,
  redirect,
  useActionData,
  useNavigation,
} from "react-router";

import { apiContext, problemMessage } from "~/api/api.server";
import { postAuthLogin } from "~/api/generated";
import { currentUser } from "~/auth/session.server";
import { formText } from "~/lib/form";

import type { Route } from "./+types/login";

export function meta() {
  return [{ title: "Вход — DevPlan" }];
}

export async function loader({ context }: Route.LoaderArgs) {
  const user = await currentUser(context);
  if (user?.FullAccess) return redirect("/");
  return null;
}

export async function action({ request, context }: Route.ActionArgs) {
  const form = await request.formData();
  const userName = formText(form, "userName").trim();
  const password = formText(form, "password");
  if (!userName || !password) {
    return data({ error: "Введите логин и пароль." }, { status: 400 });
  }

  const {
    data: result,
    error,
    response,
  } = await postAuthLogin({
    client: context.get(apiContext),
    body: { UserName: userName, Password: password },
  });
  if (!result) {
    return data(
      { error: problemMessage(error, "Не удалось войти. Повторите позже.") },
      { status: response?.status ?? 502 },
    );
  }

  switch (result.Next) {
    case "Done":
      return redirect("/");
    case "TwoFactorSetup":
      return redirect("/setup-2fa");
    case "TwoFactorCode":
      return redirect("/login/code");
  }
}

/** Экран входа: логин и пароль. Второй фактор — следующим шагом или при первом входе. */
export default function Login() {
  const result = useActionData<typeof action>();
  const navigation = useNavigation();

  return (
    <Center mih="100vh" p="md">
      <Card withBorder shadow="sm" padding="lg" w={380}>
        <Form method="post">
          <Stack>
            <Title order={2}>Вход</Title>
            {result?.error ? (
              <Alert color="red" role="alert">
                {result.error}
              </Alert>
            ) : null}
            <TextInput
              name="userName"
              label="Логин"
              autoComplete="username"
              required
              autoFocus
            />
            <PasswordInput
              name="password"
              label="Пароль"
              autoComplete="current-password"
              required
            />
            <Button type="submit" loading={navigation.state === "submitting"}>
              Войти
            </Button>
          </Stack>
        </Form>
      </Card>
    </Center>
  );
}
