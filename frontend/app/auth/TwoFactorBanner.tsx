import { Alert, Anchor } from "@mantine/core";
import { Link } from "react-router";

/**
 * Предупреждение администратору на всех экранах, пока второй фактор выключен. В рабочей системе — красным,
 * в окружении разработки — жёлтым.
 */
export function TwoFactorBanner({ development }: { development: boolean }) {
  return (
    <Alert
      color={development ? "yellow" : "red"}
      variant={development ? "light" : "filled"}
      role="alert"
      title={
        development
          ? "Второй фактор выключен"
          : "Рабочая система без второго фактора"
      }
      mb="md"
    >
      Вход только по логину и паролю.{" "}
      <Anchor
        component={Link}
        to="/settings/security"
        c={development ? undefined : "white"}
        underline="always"
      >
        Включить — «Настройки → Безопасность»
      </Anchor>
    </Alert>
  );
}
