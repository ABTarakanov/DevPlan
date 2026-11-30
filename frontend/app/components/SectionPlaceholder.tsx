import { Alert, Stack, Text, Title } from "@mantine/core";

/** Заглушка раздела: каркас этапа 00, раздел появится на своём этапе. */
export function SectionPlaceholder({
  title,
  stage,
  text,
}: {
  title: string;
  stage: string;
  text: string;
}) {
  return (
    <Stack>
      <Title order={1}>{title}</Title>
      <Text c="dimmed">{text}</Text>
      <Alert color="blue" title="Раздел в разработке">
        Появится на этапе {stage}. Сейчас работает каркас: вход, роли,
        пользователи и контракт API.
      </Alert>
    </Stack>
  );
}
