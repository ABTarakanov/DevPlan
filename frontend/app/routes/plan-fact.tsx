import { SectionPlaceholder } from "~/components/SectionPlaceholder";

export function meta() {
  return [{ title: "План / факт — DevPlan" }];
}

export default function PlanFact() {
  return (
    <SectionPlaceholder
      title="План / факт"
      stage="05"
      text="Отклонения по токенам, активным часам и календарю, ETA, уверенность и health стадии."
    />
  );
}
