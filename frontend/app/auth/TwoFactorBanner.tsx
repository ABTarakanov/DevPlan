import { Alert, Anchor } from "@mantine/core";
import { Link } from "react-router";

/**
 * Предупреждение о выключенном втором факторе. Показывается только в «Настройках → Безопасность»,
 * чтобы не отвлекать администратора на каждом экране. В рабочей системе — красным, в разработке — жёлтым.
 */
export function TwoFactorBanner({
  development,
  showLink = true,
}: {
  development: boolean;
  showLink?: boolean;
}) {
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
      {showLink ? (
        <Anchor
          component={Link}
          to="/settings/security"
          c={development ? undefined : "white"}
          underline="always"
        >
          Включить — «Настройки → Безопасность»
        </Anchor>
      ) : (
        "Включите его ниже, если нужен код при входе."
      )}
    </Alert>
  );
}
