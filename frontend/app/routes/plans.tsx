import { SectionPlaceholder } from "~/components/SectionPlaceholder";

export function meta() {
  return [{ title: "Планы — DevPlan" }];
}

export default function Plans() {
  return (
    <SectionPlaceholder
      title="Планы"
      stage="03"
      text="Версии плана стадии, шаги, оценки токенов и часов, базовый план и утверждение."
    />
  );
}
