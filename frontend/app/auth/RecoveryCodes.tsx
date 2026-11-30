import {
  Alert,
  Button,
  CopyButton,
  SimpleGrid,
  Stack,
  Text,
} from "@mantine/core";

/** Коды восстановления: показываются один раз — сразу после выдачи. */
export function RecoveryCodes({ codes }: { codes: readonly string[] }) {
  return (
    <Stack gap="sm">
      <Alert color="yellow" title="Сохраните коды восстановления">
        Они нужны, если телефона с приложением не окажется под рукой. Каждый код
        действует один раз. Больше система их не покажет — запишите или
        сохраните в надёжном месте.
      </Alert>
      <SimpleGrid cols={2} spacing="xs" aria-label="Коды восстановления">
        {codes.map((code) => (
          <Text key={code} ff="monospace" size="lg">
            {code}
          </Text>
        ))}
      </SimpleGrid>
      <CopyButton value={codes.join("\n")}>
        {({ copied, copy }) => (
          <Button variant="default" onClick={copy}>
            {copied ? "Скопировано" : "Скопировать коды"}
          </Button>
        )}
      </CopyButton>
    </Stack>
  );
}
